using System;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.Scroll;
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
    [InlineData(-20, "DOWN", -1)] // Moving the hand up scrolls down
    [InlineData(20, "UP", 1)]
    public void AFastSwipe_Scrolls(float pixelsPerFrame, string direction, int sign)
    {
        Move(pixelsPerFrame, frames: 4);

        Assert.Equal(direction, _detector.LastSwipeDirection);
        Assert.Equal(sign, Math.Sign(_detector.State.MomentumVelocity));
        Assert.True(_detector.State.WaitingForRest);
    }

    // 25 pixels would be enough, but the movement takes too long.
    [Fact]
    public void ASlowMovement_DoesNotScroll()
    {
        Move(2, frames: 60);

        Assert.Equal(0, _detector.State.MomentumVelocity);
        Assert.True(_detector.State.History.Count <= 9, $"{_detector.State.History.Count} values are older than 250 ms.");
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

        Assert.Equal("DOWN", _detector.LastSwipeDirection);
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
        Assert.True(displacement > SwipeState.MinDistance);
        Assert.True(_detector.State.LastSlope < -SwipeState.MinSpeed);
        Assert.Equal(0, _detector.State.MomentumVelocity);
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

    private void Move(float pixelsPerFrame, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            _y += pixelsPerFrame;
            _time.Advance(FrameTime);
            _detector.NotifyPointerActive(); // Keep the scrolling switched on
            _detector.Update(HandPoses.Create(HandPose.Open, 640, _y));
        }
    }
}
