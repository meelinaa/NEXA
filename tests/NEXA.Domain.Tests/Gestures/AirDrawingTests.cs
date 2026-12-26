using System;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.Drawing;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="AirDrawing"/>, which draws lines in the air.
/// </summary>
public class AirDrawingTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly AirDrawing _drawing;

    public AirDrawingTests()
    {
        _drawing = new AirDrawing(_time);
    }

    [Fact]
    public void APinch_DrawsALineBetweenTheThumbAndTheIndexFinger()
    {
        for (int i = 0; i < 10; i++)
        {
            Show(HandPoses.Create(HandPose.PointingPinch, 500 + 10 * i));
        }

        Assert.True(_drawing.IsDrawing);
        Vector2[] line = [.. Assert.Single(_drawing.Lines)];
        Assert.Equal(10, line.Length);
        TrackedHand last = HandPoses.Create(HandPose.PointingPinch, 590);
        Assert.Equal((last.SmoothedLandmarks2D[4] + last.SmoothedLandmarks2D[8]) / 2f, line[^1]);
    }

    [Fact]
    public void OpeningThePinch_EndsTheLine_AndTheNextPinchStartsANewOne()
    {
        Show(HandPoses.Create(HandPose.PointingPinch, 500));
        Show(HandPoses.Create(HandPose.PointingPinch, 520));
        Show(HandPoses.Create(HandPose.Pointing, 540));
        Assert.False(_drawing.IsDrawing);
        Show(HandPoses.Create(HandPose.PointingPinch, 560));

        Assert.Equal([2, 1], [.. _drawing.Lines.Select(line => line.Count)]);
    }

    // A trembling hand must not add a point in every frame
    [Theory]
    [InlineData(1.5f, 1)]
    [InlineData(2.5f, 2)]
    public void PointsThatAreTooClose_AreLeftOut(float step, int expected)
    {
        Show(HandPoses.Create(HandPose.PointingPinch, 500));
        Show(HandPoses.Create(HandPose.PointingPinch, 500 + step));

        Assert.Equal(expected, Assert.Single(_drawing.Lines).Count);
    }

    // The same limits as for clicking: touching below 0.25 palm sizes, released above 0.4
    [Theory]
    [InlineData(0.2, 0.3, 2)]
    [InlineData(0.2, 0.45, 1)]
    [InlineData(0.3, 0.3, 0)]
    public void ThePinch_UsesTheLimitsOfTheClick(double first, double second, int points)
    {
        Show(Fingers(first, 500));
        Show(Fingers(second, 520));

        Assert.Equal(points, _drawing.Lines.Sum(line => line.Count));
    }

    [Fact]
    public void AnOpenHandHeldStill_ErasesEverything()
    {
        Show(HandPoses.Create(HandPose.PointingPinch, 500));
        Show(HandPoses.Create(HandPose.Pointing, 500));

        for (int i = 0; i < 17; i++)
        {
            Show(HandPoses.Create(HandPose.Open));
        }

        Assert.Single(_drawing.Lines);
        Assert.InRange(_drawing.EraseProgress, 0.85f, 0.95f);

        Show(HandPoses.Create(HandPose.Open));
        Show(HandPoses.Create(HandPose.Open));
        Show(HandPoses.Create(HandPose.Open));

        Assert.Empty(_drawing.Lines);
        Assert.Equal(0f, _drawing.EraseProgress);
    }

    [Fact]
    public void AnotherPose_StopsTheErasing()
    {
        Show(HandPoses.Create(HandPose.PointingPinch, 500));
        for (int i = 0; i < 15; i++)
        {
            Show(HandPoses.Create(HandPose.Open));
        }

        Show(HandPoses.Create(HandPose.L));
        for (int i = 0; i < 15; i++)
        {
            Show(HandPoses.Create(HandPose.Open));
        }

        Assert.Single(_drawing.Lines);
    }

    // In a fist, the thumb lies near the index finger too
    [Fact]
    public void AFist_DoesNotDraw()
    {
        TrackedHand fist = HandPoses.Create(HandPose.Fist);
        fist.SmoothedLandmarks2D[4] = fist.SmoothedLandmarks2D[8] + new Vector2(3f, 3f);

        Show(fist);

        Assert.Empty(_drawing.Lines);
    }

    // Erasing needs the open hand without a break
    [Fact]
    public void ALostHand_StartsTheErasingAgain()
    {
        Show(HandPoses.Create(HandPose.PointingPinch, 500));
        for (int i = 0; i < 15; i++)
        {
            Show(HandPoses.Create(HandPose.Open));
        }

        Show(null);
        for (int i = 0; i < 8; i++)
        {
            Show(HandPoses.Create(HandPose.Open));
        }

        Assert.Single(_drawing.Lines);
    }

    // After erasing, the full number of points is available again
    [Fact]
    public void AfterErasing_NewLinesHaveAllThePoints()
    {
        DrawLine(15_000);
        _drawing.Clear();

        DrawLine(6_000);
        DrawLine(6_000);

        Assert.Equal(2, _drawing.Lines.Count);
    }

    [Fact]
    public void WithoutAHand_TheLineEnds_ButStays()
    {
        Show(HandPoses.Create(HandPose.PointingPinch, 500));

        Show(null);

        Assert.False(_drawing.IsDrawing);
        Assert.Single(_drawing.Lines);
        Assert.Equal(0f, _drawing.EraseProgress);
    }

    [Fact]
    public void TooManyPoints_RemoveTheOldestLines()
    {
        for (int line = 0; line < 3; line++)
        {
            for (int i = 0; i < 9000; i++)
            {
                Show(HandPoses.Create(HandPose.PointingPinch, 100 + 3 * (i % 300), 100 + i / 300 * 3));
            }

            Show(HandPoses.Create(HandPose.Pointing));
        }

        Assert.Equal(2, _drawing.Lines.Count);
        Assert.InRange(_drawing.Lines.Sum(line => line.Count), 1, AirDrawing.MaxPoints);
    }

    [Fact]
    public void Clear_ErasesEverything()
    {
        Show(HandPoses.Create(HandPose.PointingPinch, 500));

        _drawing.Clear();

        Assert.Empty(_drawing.Lines);
        Assert.False(_drawing.IsDrawing);
    }

    private void DrawLine(int points)
    {
        for (int i = 0; i < points; i++)
        {
            Show(HandPoses.Create(HandPose.PointingPinch, 100 + 3 * (i % 300), 100 + i / 300 * 3));
        }

        Show(HandPoses.Create(HandPose.Pointing));
    }

    // A pointing hand whose thumb tip is the given number of palm sizes away from the index fingertip
    private static TrackedHand Fingers(double palmSizes, float x)
    {
        TrackedHand hand = HandPoses.Create(HandPose.Pointing, x);
        hand.SmoothedLandmarks2D[4] = hand.SmoothedLandmarks2D[8] + new Vector2(0f, (float)(palmSizes * hand.PalmSize));
        hand.Gesture = HandGesture.PinchClosed;
        return hand;
    }

    private void Show(TrackedHand? hand)
    {
        _time.Advance(TimeSpan.FromMilliseconds(33));
        _drawing.Update(hand);
    }
}
