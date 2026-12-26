using System;
using System.Collections.Generic;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures;
using NEXA.Domain.Gestures.Brightness;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="BrightnessDetector"/> and the shared <see cref="RotaryDial"/>.
/// </summary>
public class BrightnessDetectorTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly BrightnessDetector _detector;

    public BrightnessDetectorTests()
    {
        _detector = new BrightnessDetector(_time);
    }

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(90.0, 90.0)]
    [InlineData(-30.0, -30.0)]
    public void TheDial_FollowsTheIndexFinger(double rotation, double expectedChange)
    {
        double start = RotaryDial.GetAngle(HandPoses.Create(HandPose.L));
        double angle = RotaryDial.GetAngle(HandPoses.Create(HandPose.L, rotation: rotation));

        Assert.Equal(expectedChange, RotaryDial.GetRotation(angle, start), precision: 3);
    }

    [Theory]
    [InlineData(170.0, -170.0, 20.0)] // Across the left edge
    [InlineData(-170.0, 170.0, -20.0)]
    [InlineData(10.0, 11.5, 0.0)] // Within the dead zone
    [InlineData(10.0, 12.5, 2.5)]
    public void TheRotation_WrapsAround_AndIgnoresTrembling(double baseline, double angle, double expected)
    {
        Assert.Equal(expected, RotaryDial.GetRotation(angle, baseline), precision: 6);
    }

    // 75 degrees turn the brightness from 0 to 100 %
    [Theory]
    [InlineData(15.0, 70)]
    [InlineData(-15.0, 30)]
    [InlineData(60.0, 100)]
    [InlineData(-60.0, 0)]
    public void TurningTheLeftL_ChangesTheBrightness(double rotation, int expected)
    {
        Assert.Null(Show(Left(0), current: 50));

        int? result = null;
        for (double r = 0; Math.Abs(r) <= Math.Abs(rotation); r += Math.Sign(rotation) * 0.5)
        {
            result = Show(Left(r), current: 50) ?? result;
        }

        // Changes below 2 % are not sent, except at the ends of the scale
        Assert.InRange(result!.Value, expected is 0 or 100 ? expected : expected - 1, expected is 0 or 100 ? expected : expected + 1);
        Assert.Equal(result, _detector.Brightness);
    }

    // The right hand changes the volume
    [Fact]
    public void TheRightL_DoesNotChangeTheBrightness()
    {
        for (int i = 0; i < 30; i++)
        {
            Assert.Null(Show(HandPoses.Create(HandPose.L, rotation: i * 2), current: 50));
        }

        Assert.False(_detector.IsActive);
    }

    // Screens react slowly, so changes below 2 % are not sent
    [Fact]
    public void SmallChanges_AreNotSent()
    {
        List<int> sent = [];
        for (double r = 0; r <= 4.0; r += 0.1)
        {
            if (Show(Left(r), current: 50) is { } percent)
            {
                sent.Add(percent);
            }
        }

        Assert.Equal([53, 55], sent);
    }

    [Fact]
    public void WithoutAKnownBrightness_TheDialStartsInTheMiddle()
    {
        Show(Left(0), current: null);

        Assert.Equal(50, _detector.Brightness);
        Assert.True(_detector.IsActive);
        Assert.Equal(HandPoses.Create(HandPose.L, isLeft: true).SmoothedLandmarks2D[9], _detector.DialCenter);
    }

    [Fact]
    public void AnotherPose_EndsTheTurning_AndTheNextLStartsWithTheScreen()
    {
        Show(Left(0), current: 50);
        Show(Left(30), current: 50);
        for (int i = 0; i < 20; i++)
        {
            Show(HandPoses.Create(HandPose.Fist, isLeft: true), current: 90);
        }

        Assert.False(_detector.IsActive);
        Show(Left(30), current: 90);
        Assert.Equal(90, _detector.Brightness);
    }

    [Fact]
    public void WhenSwitchedOff_NothingHappens()
    {
        _detector.Enabled = false;

        Show(Left(0), current: 50);
        Assert.Null(Show(Left(40), current: 50));
        Assert.False(_detector.IsActive);
    }

    [Fact]
    public void Reset_EndsTheTurning()
    {
        Show(Left(0), current: 50);

        _detector.Reset();

        Assert.False(_detector.IsActive);
    }

    private static TrackedHand Left(double rotation)
    {
        return HandPoses.Create(HandPose.L, rotation: rotation, isLeft: true);
    }

    private int? Show(TrackedHand hand, int? current)
    {
        _time.Advance(TimeSpan.FromMilliseconds(33));
        return _detector.Update(hand, current);
    }
}
