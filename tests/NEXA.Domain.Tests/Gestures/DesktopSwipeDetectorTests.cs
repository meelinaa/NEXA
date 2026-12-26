using System;
using System.Collections.Generic;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.Desktop;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="DesktopSwipeDetector"/>, which switches the virtual desktop with three fingers.
/// </summary>
public class DesktopSwipeDetectorTests
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(33);

    private readonly FakeTimeProvider _time = new();
    private readonly DesktopSwipeDetector _detector;

    public DesktopSwipeDetectorTests()
    {
        _detector = new DesktopSwipeDetector(_time);
    }

    [Fact]
    public void ThreeFingers_AreRecognized()
    {
        Assert.True(DesktopSwipeDetector.HasThreeFingers(HandPoses.Create(HandPose.ThreeFingers)));
    }

    [Fact]
    public void WithoutTheIndexFinger_ItIsNotThreeFingers()
    {
        TrackedHand hand = HandPoses.Create(HandPose.ThreeFingers);
        hand.SmoothedLandmarks2D[7] = hand.SmoothedLandmarks2D[5] + new Vector2(-4f, -12f);
        hand.SmoothedLandmarks2D[8] = hand.SmoothedLandmarks2D[5] + new Vector2(4f, 6f);

        Assert.Equal(FingerState.Folded, HandShape.Of(hand).Index);
        Assert.False(DesktopSwipeDetector.HasThreeFingers(hand));
    }

    // The open hand scrolls, four fingers have their own meaning, and the other poses are used by other gestures
    [Theory]
    [InlineData(HandPose.Open)]
    [InlineData(HandPose.FourFingers)]
    [InlineData(HandPose.Pointing)]
    [InlineData(HandPose.Peace)]
    [InlineData(HandPose.Fist)]
    [InlineData(HandPose.L)]
    [InlineData(HandPose.Claw)]
    public void OtherPoses_AreNotThreeFingers(HandPose pose)
    {
        Assert.False(DesktopSwipeDetector.HasThreeFingers(HandPoses.Create(pose)));
        Assert.Empty(Swipe(pose, -30f));
        Assert.False(_detector.IsThreeFingers);
    }

    // As on a touchpad: the content follows the hand, so a swipe to the left brings the desktop on the right
    [Theory]
    [InlineData(-30f, DesktopDirection.Right)]
    [InlineData(30f, DesktopDirection.Left)]
    public void AQuickSwipe_SwitchesTheDesktopOnce(float step, DesktopDirection expected)
    {
        List<DesktopDirection> switches = Swipe(HandPose.ThreeFingers, step, frames: 12);

        Assert.Equal([expected], switches);
        Assert.Equal(expected, _detector.LastDirection);
        Assert.True(_detector.InCooldown);
    }

    // 0.8 palm sizes within 300 ms: three steps of 27 % are 0.81, three steps of 26 % are only 0.78
    [Theory]
    [InlineData(100f, 0.27, true)]
    [InlineData(100f, 0.26, false)]
    [InlineData(50f, 0.27, true)]
    [InlineData(50f, 0.26, false)]
    [InlineData(200f, 0.27, true)]
    [InlineData(200f, 0.26, false)]
    public void TheDistance_IsMeasuredInPalmSizes(float size, double step, bool switches)
    {
        double palmSize = HandPoses.Create(HandPose.ThreeFingers, size: size).PalmSize;

        List<DesktopDirection> result = Swipe(HandPose.ThreeFingers, -(float)(step * palmSize), frames: 4, size: size);

        Assert.Equal(switches, result.Count == 1);
    }

    [Fact]
    public void ASlowMovement_DoesNotSwitch()
    {
        // Two palm sizes in total, but only 0.66 within 300 ms
        Assert.Empty(Swipe(HandPose.ThreeFingers, -7f, frames: 30));
    }

    [Theory]
    [InlineData(0.40, true)]
    [InlineData(0.50, false)]
    public void TheHand_MayOnlyMoveALittleUpOrDown(double drift, bool switches)
    {
        double palmSize = HandPoses.Create(HandPose.ThreeFingers).PalmSize;
        float down = (float)(drift * palmSize / 3);

        List<DesktopDirection> result = Swipe(HandPose.ThreeFingers, -30f, frames: 4, down: down);

        Assert.Equal(switches, result.Count == 1);
    }

    [Fact]
    public void AfterTheCooldown_TheDesktopCanBeSwitchedAgain()
    {
        Assert.Single(Swipe(HandPose.ThreeFingers, -30f, frames: 4));

        // A hand that swipes back within the cooldown does not switch back
        Assert.Empty(Swipe(HandPose.ThreeFingers, 30f, frames: 20, startX: 540));
        Assert.True(_detector.InCooldown);

        _time.Advance(DesktopSwipeDetector.Cooldown);
        Assert.Equal([DesktopDirection.Left], Swipe(HandPose.ThreeFingers, 30f, frames: 4));
    }

    [Fact]
    public void TheCooldown_LastsEightHundredMilliseconds()
    {
        Assert.Single(Swipe(HandPose.ThreeFingers, -30f, frames: 4));

        _time.Advance(TimeSpan.FromMilliseconds(790));
        Assert.True(_detector.InCooldown);
        _time.Advance(TimeSpan.FromMilliseconds(20));
        Assert.False(_detector.InCooldown);
    }

    // Otherwise, the movement of an open hand would still count when the pinky folds
    [Fact]
    public void AnotherPose_StartsTheSwipeAgain()
    {
        Swipe(HandPose.ThreeFingers, -30f, frames: 2, startX: 700);
        Swipe(HandPose.Open, -30f, frames: 1, startX: 640);

        Assert.Empty(Swipe(HandPose.ThreeFingers, -30f, frames: 2, startX: 610));
        Assert.False(_detector.InCooldown);
    }

    [Fact]
    public void Suspend_ForgetsTheMovement()
    {
        Swipe(HandPose.ThreeFingers, -30f, frames: 2, startX: 700);
        Assert.True(_detector.IsThreeFingers);

        _detector.Suspend();
        Assert.False(_detector.IsThreeFingers);

        Assert.Empty(Swipe(HandPose.ThreeFingers, -30f, frames: 2, startX: 640));
    }

    [Fact]
    public void WhenSwitchedOff_NothingHappens()
    {
        _detector.Enabled = false;

        Assert.Empty(Swipe(HandPose.ThreeFingers, -30f));
        Assert.False(_detector.IsThreeFingers);
        Assert.Null(_detector.LastDirection);
    }

    [Fact]
    public void WithoutAHand_NothingHappens()
    {
        _time.Advance(FrameTime);
        Assert.Null(_detector.Update(null));
        Assert.False(_detector.IsThreeFingers);
    }

    [Fact]
    public void TheLastPosition_IsWhereTheSwitchHappened()
    {
        TrackedHand? last = null;
        for (int i = 0; i < 5 && _detector.LastDirection == null; i++)
        {
            last = HandPoses.Create(HandPose.ThreeFingers, 700 - 30 * i);
            _time.Advance(FrameTime);
            _detector.Update(last);
        }

        Assert.Equal(last!.PalmCenter, _detector.LastPosition);
    }

    private List<DesktopDirection> Swipe(
        HandPose pose, float step, int frames = 8, float startX = 700, float down = 0, float size = 100)
    {
        List<DesktopDirection> switches = [];
        for (int i = 0; i < frames; i++)
        {
            _time.Advance(FrameTime);
            if (_detector.Update(HandPoses.Create(pose, startX + step * i, 360 + down * i, size)) is { } direction)
            {
                switches.Add(direction);
            }
        }

        return switches;
    }
}
