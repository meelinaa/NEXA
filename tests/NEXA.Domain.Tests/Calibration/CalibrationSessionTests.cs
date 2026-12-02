using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Calibration;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Calibration;

/// <summary>
/// Unit tests for <see cref="CalibrationSession"/> and <see cref="CalibrationResult"/>.
/// </summary>
public class CalibrationSessionTests
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(33);
    private static readonly Vector2[] Corners = [new(200, 150), new(1080, 150), new(1080, 570), new(200, 570)];

    private readonly FakeTimeProvider _time = new();
    private readonly CalibrationSession _session;

    public CalibrationSessionTests()
    {
        _session = new CalibrationSession(_time);
    }

    // Simulated trembling of a known strength must always lead to matching values
    [Theory]
    [InlineData(0.002)]
    [InlineData(0.01)]
    [InlineData(0.02)]
    [InlineData(0.03)]
    [InlineData(0.06)]
    public void AKnownTrembling_LeadsToMatchingValues(double tremor)
    {
        CalibrationResult result = Calibrate(tremor, seed: 7);

        Assert.InRange(result.Tremor, tremor * 0.75, tremor * 1.25);
        double extra = Math.Max(0, result.Tremor - 0.01);
        Assert.Equal(Math.Clamp(28 + extra * 1500, 28, 80), result.DwellRadiusPixels, 0.01);
        Assert.Equal((int)Math.Clamp(850 + extra * 10_000, 850, 2000), result.DwellClickMilliseconds);
        Assert.Equal(Math.Clamp(1.2 - extra * 30, 0.3, 1.2), result.MinCutoffFrequency, 6);
    }

    // A steady hand keeps the normal settings
    [Fact]
    public void ASteadyHand_KeepsTheNormalSettings()
    {
        CalibrationResult result = Calibrate(0.007, seed: 2);

        Assert.Equal((28f, 850, 1.2), (result.DwellRadiusPixels, result.DwellClickMilliseconds, result.MinCutoffFrequency));
    }

    // Each corner needs 1.5 seconds of rest
    [Theory]
    [InlineData(1.2, false)]
    [InlineData(1.6, true)]
    public void EachCorner_NeedsOneAndAHalfSeconds(double seconds, bool counts)
    {
        _session.Start();

        for (double elapsed = 0; elapsed < seconds; elapsed += FrameTime.TotalSeconds)
        {
            Show(HandPoses.CreateAtFingertip(HandPose.Pointing, 200, 150));
        }

        Assert.Equal(counts ? CalibrationCorner.TopRight : CalibrationCorner.TopLeft, _session.CurrentCorner);
    }

    // A stronger trembling never leads to a smaller click radius or a weaker filter
    [Fact]
    public void MoreTrembling_NeverLeadsToLessTolerance()
    {
        CalibrationResult? previous = null;
        foreach (double tremor in new[] { 0.0, 0.01, 0.015, 0.02, 0.03, 0.04, 0.08 })
        {
            CalibrationResult result = Calibrate(tremor, seed: 3);
            if (previous != null)
            {
                Assert.True(result.DwellRadiusPixels >= previous.DwellRadiusPixels);
                Assert.True(result.DwellClickMilliseconds >= previous.DwellClickMilliseconds);
                Assert.True(result.MinCutoffFrequency <= previous.MinCutoffFrequency);
            }

            previous = result;
        }
    }

    // The corners that the hand reaches become the edges of the screen
    [Fact]
    public void TheReachedCorners_DecideTheMargin()
    {
        CalibrationResult result = Calibrate(0.005, seed: 1);

        // On average 0.156 to the sides and 0.208 to the top and bottom
        Assert.Equal(0.182, result.MarginPercent, 0.005);
    }

    [Theory]
    [InlineData(0.0, 0.0, CalibrationResult.MinMargin)]
    [InlineData(0.5, 0.5, CalibrationResult.MaxMargin)]
    public void TheMargin_StaysWithinItsLimits(double x, double y, float expected)
    {
        CornerMeasurement[] corners =
        [
            new(new Vector2((float)(1280 * x), (float)(720 * y)), 0.0),
            new(new Vector2((float)(1280 * (1 - x)), (float)(720 * y)), 0.0),
            new(new Vector2((float)(1280 * (1 - x)), (float)(720 * (1 - y))), 0.0),
            new(new Vector2((float)(1280 * x), (float)(720 * (1 - y))), 0.0)
        ];

        Assert.Equal(expected, CalibrationResult.FromMeasurements(corners, 1280, 720).MarginPercent, 0.0001);
    }

    [Fact]
    public void AVeryStrongTrembling_StaysWithinTheLimits()
    {
        CornerMeasurement[] corners = [.. Corners.Select(corner => new CornerMeasurement(corner, 1.0))];

        CalibrationResult result = CalibrationResult.FromMeasurements(corners, 1280, 720);

        Assert.Equal((80f, 2000, 0.3), (result.DwellRadiusPixels, result.DwellClickMilliseconds, result.MinCutoffFrequency));
    }

    [Fact]
    public void TheCorners_AreMeasuredInOrder()
    {
        _session.Start();
        Assert.Equal(CalibrationCorner.TopLeft, _session.CurrentCorner);

        Hold(Corners[0], 0.0, new Random(1));
        Assert.Equal(CalibrationCorner.TopRight, _session.CurrentCorner);
        Hold(Corners[1], 0.0, new Random(1));
        Assert.Equal(CalibrationCorner.BottomRight, _session.CurrentCorner);
    }

    // A hand on the way to a corner, or in the wrong corner, does not count
    [Fact]
    public void AHoldInTheWrongQuarter_DoesNotCount()
    {
        _session.Start();

        Hold(Corners[2], 0.0, new Random(1));

        Assert.Equal(CalibrationCorner.TopLeft, _session.CurrentCorner);
        Assert.Equal(0f, _session.Progress);
    }

    [Fact]
    public void AHandThatMovesAway_StartsTheHoldAgain()
    {
        _session.Start();

        for (int i = 0; i < 30; i++)
        {
            Show(HandPoses.CreateAtFingertip(HandPose.Pointing, 150 + (i % 2) * 60, 150));
        }

        Assert.Equal(CalibrationCorner.TopLeft, _session.CurrentCorner);
        Assert.InRange(_session.Progress, 0f, 0.05f);
    }

    [Theory]
    [InlineData(HandPose.Fist)]
    [InlineData(HandPose.ThumbsUp)]
    public void OnlyAnExtendedIndexFinger_Counts(HandPose pose)
    {
        _session.Start();

        for (int i = 0; i < 60; i++)
        {
            Show(HandPoses.Create(pose, 200, 150));
        }

        Assert.Equal(CalibrationCorner.TopLeft, _session.CurrentCorner);
    }

    [Fact]
    public void Cancel_StopsWithoutAResult_AndStartBeginsAgain()
    {
        _session.Start();
        Hold(Corners[0], 0.0, new Random(1));

        _session.Cancel();
        Assert.False(_session.IsRunning);
        Assert.Null(_session.CurrentCorner);
        Assert.Null(_session.Result);

        _session.Start();
        Assert.Equal(CalibrationCorner.TopLeft, _session.CurrentCorner);
    }

    [Fact]
    public void WithoutAStart_NothingIsMeasured()
    {
        Assert.False(Show(HandPoses.CreateAtFingertip(HandPose.Pointing, 200, 150)));
        Assert.Null(_session.CurrentCorner);
    }

    private CalibrationResult Calibrate(double tremor, int seed)
    {
        Random random = new(seed);
        _session.Start();
        bool finished = false;
        foreach (Vector2 corner in Corners)
        {
            finished = Hold(corner, tremor, random);
        }

        Assert.True(finished);
        Assert.False(_session.IsRunning);
        return _session.Result!;
    }

    // Holds the fingertip at a corner with trembling of the given strength in palm sizes, until the corner counts
    private bool Hold(Vector2 corner, double tremor, Random random)
    {
        double palmSize = HandPoses.Create(HandPose.Pointing).PalmSize;
        double perAxis = tremor * palmSize / Math.Sqrt(2); // Two axes together give the measured spread
        for (int i = 0; i < 60; i++)
        {
            float x = corner.X + (float)(Gaussian(random) * perAxis);
            float y = corner.Y + (float)(Gaussian(random) * perAxis);
            if (Show(HandPoses.CreateAtFingertip(HandPose.Pointing, x, y)))
            {
                return true;
            }

            if (_session.Progress == 0f && i > 0)
            {
                return false;
            }
        }

        return false;
    }

    private static double Gaussian(Random random)
    {
        return Math.Sqrt(-2.0 * Math.Log(1.0 - random.NextDouble())) * Math.Cos(2.0 * Math.PI * random.NextDouble());
    }

    private bool Show(TrackedHand hand)
    {
        _time.Advance(FrameTime);
        return _session.Update(hand, 1280, 720);
    }
}
