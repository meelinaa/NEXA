using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.Scroll;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Tests how <see cref="ScrollDetector"/> recognizes swipes and adds their momentum. The camera runs at 30 FPS.
/// </summary>
public class ScrollDetectorSwipeTests
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromSeconds(1.0 / 30.0);

    private readonly FakeTimeProvider _time = new();
    private readonly ScrollDetector _detector;
    private float _y = 360;

    public ScrollDetectorSwipeTests()
    {
        _detector = new ScrollDetector(_time);
        _detector.NotifyPointerActive();
    }

    [Theory]
    [InlineData(-20, ScrollDirection.Down, -1)]
    [InlineData(20, ScrollDirection.Up, 1)]
    public void AFastSwipe_Scrolls(float pixelsPerFrame, ScrollDirection direction, int sign)
    {
        Assert.Null(_detector.LastSwipeDirection);

        Move(pixelsPerFrame, frames: 4);

        Assert.Equal(direction, _detector.LastSwipeDirection);
        Assert.Equal(sign, Math.Sign(_detector.State.MomentumVelocity));
        Assert.True(_detector.State.WaitingForRest);
    }

    // An open hand does not have to point up.
    [Theory]
    [InlineData(HandGesture.HandUp)]
    [InlineData(HandGesture.HandDown)]
    [InlineData(HandGesture.OpenPalm)]
    public void EveryOpenHand_CanScroll(HandGesture gesture)
    {
        Move(20, frames: 4, gesture: gesture);

        Assert.NotEqual(0, _detector.State.MomentumVelocity);
    }

    // Half-closed hands are often relaxed hands that are not supposed to scroll.
    [Theory]
    [InlineData(HandPose.HalfClosed)]
    [InlineData(HandPose.Claw)]
    public void AHalfClosedHand_DoesNotScroll(HandPose pose)
    {
        Assert.Equal(HandGesture.Other, HandPoses.Create(pose).Gesture);

        Move(20, frames: 10, pose: pose);

        Assert.Equal(0, _detector.State.MomentumVelocity);
    }

    // A fast hand is blurry and often looks half-closed. But an open hand must have been visible a moment ago.
    [Theory]
    [InlineData(34, true)]
    [InlineData(120, true)]
    [InlineData(300, false)]
    public void AnOpenHandThatBecomesUnclear_CanContinueASwipe(int pauseMilliseconds, bool isSwipe)
    {
        Move(0, frames: 1);
        _time.Advance(TimeSpan.FromMilliseconds(pauseMilliseconds) - FrameTime);

        Move(20, frames: 8, pose: HandPose.HalfClosed);

        Assert.Equal(isSwipe, _detector.State.MomentumVelocity != 0);
    }

    [Fact]
    public void AfterAnInterruption_AnOpenHandMustBeVisibleAgain()
    {
        Move(0, frames: 1);
        _detector.Suspend();

        Move(20, frames: 8, pose: HandPose.HalfClosed);

        Assert.Equal(0, _detector.State.MomentumVelocity);
    }

    // The distance would be large enough, but the movement takes too long.
    [Fact]
    public void ASlowMovement_DoesNotScroll()
    {
        Move(2, frames: 60);

        Assert.Equal(0, _detector.State.MomentumVelocity);
        Assert.True(_detector.State.History.Count <= 9, $"{_detector.State.History.Count} values are older than 250 ms.");
    }

    // The hand moves fast enough, but stops after 0.1 seconds.
    [Theory]
    [InlineData(0.24, false)]
    [InlineData(0.27, true)]
    public void ASwipeThatIsTooShort_DoesNotScroll(double palmSizes, bool isSwipe)
    {
        float pixels = (float)(palmSizes * HandPoses.Create(HandPose.Open).PalmSize);

        Move(0, frames: 1);
        Move(pixels / 3, frames: 3);
        bool hasScrolled = _detector.State.MomentumVelocity != 0;
        Assert.True(Math.Abs(_detector.State.LastVelocity) > SwipeState.MinSpeed);
        Move(0, frames: 10);

        Assert.Equal((isSwipe, isSwipe), (hasScrolled, _detector.State.MomentumVelocity != 0));
    }

    // Scrolling continues after a swipe, gets slower and ends by itself.
    [Theory]
    [InlineData(-20)]
    [InlineData(20)]
    public void TheMomentum_FadesOut(float pixelsPerFrame)
    {
        Move(pixelsPerFrame, frames: 4);
        int sign = Math.Sign(pixelsPerFrame);
        List<int> deltas = [];
        double last = Math.Abs(_detector.State.MomentumVelocity);

        for (int i = 0; i < 60 && _detector.State.HasActiveMomentum; i++)
        {
            _time.Advance(FrameTime);
            deltas.Add(_detector.UpdateMomentum()?.WheelDelta ?? 0);

            double current = Math.Abs(_detector.State.MomentumVelocity);
            Assert.True(current < last);
            last = current;
        }

        Assert.False(_detector.State.HasActiveMomentum);
        Assert.Null(_detector.UpdateMomentum());
        Assert.Equal(0, _detector.State.MomentumVelocity);
        Assert.All(deltas, delta => Assert.Equal(0, delta % 120));
        Assert.True(deltas.Sum() * sign >= 360, $"The swipe scrolled by {deltas.Sum()}.");
        Assert.True(deltas[..5].Sum() * sign > deltas[5..].Sum() * sign, "Most of the scrolling happens at the beginning.");
    }

    [Fact]
    public void TheSameSwipe_IsOnlyCountedOnce()
    {
        Move(20, frames: 4);
        double momentum = _detector.State.MomentumVelocity;

        Move(20, frames: 12);

        Assert.Equal(momentum, _detector.State.MomentumVelocity);
    }

    [Fact]
    public void AfterARest_TheNextSwipeInTheSameDirectionAddsUp()
    {
        Move(20, frames: 4);
        double first = _detector.State.MomentumVelocity;

        Move(0, frames: 15);
        Assert.False(_detector.State.WaitingForRest);
        Move(20, frames: 12);

        Assert.True(_detector.State.MomentumVelocity > first);
        Assert.True(_detector.State.MomentumVelocity <= 240);
    }

    [Fact]
    public void ManySwipes_DoNotExceedTheLimit()
    {
        for (int i = 0; i < 10; i++)
        {
            Move(-40, frames: 12);
            Move(0, frames: 15);
        }

        Assert.Equal(-240, _detector.State.MomentumVelocity);
    }

    [Fact]
    public void ASwipeInTheOtherDirection_ReplacesTheMomentum()
    {
        Move(20, frames: 4);
        Move(0, frames: 15);

        Move(-20, frames: 12);

        Assert.Equal(ScrollDirection.Down, _detector.LastSwipeDirection);
        Assert.Equal(-_detector.LastInitialVelocity, _detector.State.MomentumVelocity);
    }

    // A single wrong position can make the trend point in the other direction than the whole movement.
    [Fact]
    public void AWrongPosition_IsNotASwipe()
    {
        foreach (float step in new[] { 0f, 180f, -170f, 20f })
        {
            Move(step, frames: 1);
        }

        double displacement = _detector.State.History.Last().Y - _detector.State.History.Peek().Y;
        Assert.True(displacement / HandPoses.Create(HandPose.Open).PalmSize > SwipeState.MinDistance);
        Assert.True(_detector.State.LastVelocity < -SwipeState.MinSpeed);
        Assert.Equal(0, _detector.State.MomentumVelocity);
    }

    // A hand that is twice as far away only moves half as many pixels. At 30 FPS, the minimum speed of 1.6 palm sizes
    // per second is a little more than 0.053 palm sizes per frame.
    [Theory]
    [InlineData(40f, 0.055, true)]
    [InlineData(100f, 0.055, true)]
    [InlineData(250f, 0.055, true)]
    [InlineData(40f, 0.052, false)]
    [InlineData(100f, 0.052, false)]
    [InlineData(250f, 0.052, false)]
    public void TheSizeOfTheHand_DoesNotMatter(float size, double palmSizesPerFrame, bool isSwipe)
    {
        float pixelsPerFrame = (float)(palmSizesPerFrame * HandPoses.Create(HandPose.Open, size: size).PalmSize);

        Move(pixelsPerFrame, frames: 10, size);

        Assert.Equal(isSwipe, _detector.State.MomentumVelocity != 0);
    }

    [Fact]
    public void TheRemainingTime_CountsDown()
    {
        Assert.Equal(3, _detector.RemainingWindowSeconds, 3);

        _time.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal(1, _detector.RemainingWindowSeconds, 3);

        _time.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal(0, _detector.RemainingWindowSeconds);
        Assert.False(_detector.IsWindowActive);
    }

    private void Move(
        float pixelsPerFrame, int frames, float size = 100, HandPose pose = HandPose.Open, HandGesture? gesture = null)
    {
        for (int i = 0; i < frames; i++)
        {
            _y += pixelsPerFrame;
            _time.Advance(FrameTime);
            _detector.NotifyPointerActive(); // Keep the scrolling switched on

            TrackedHand hand = HandPoses.Create(pose, 640, _y, size);
            hand.Gesture = gesture ?? hand.Gesture;
            _detector.Update(hand);
        }
    }
}
