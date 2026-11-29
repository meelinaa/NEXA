using System;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.WindowGrab;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="WindowGrabDetector"/>, which holds a window with a fist.
/// </summary>
public class WindowGrabDetectorTests
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(33);

    private readonly FakeTimeProvider _time = new();
    private readonly FakeInputSink _inputSink = new();
    private readonly WindowGrabDetector _detector;

    public WindowGrabDetectorTests()
    {
        _detector = new WindowGrabDetector(1920, 1080, time: _time);
    }

    [Fact]
    public void Fist_HoldsTheWindowAfterTwoSeconds()
    {
        Update(TimeSpan.FromSeconds(1.9), "Fist");
        Assert.False(_detector.State.IsGrabbed);

        Update(TimeSpan.FromSeconds(0.2), "Fist");
        Assert.True(_detector.State.IsGrabbed);
        Assert.NotEqual(IntPtr.Zero, _detector.State.TargetHwnd);
        Assert.Equal(new Size(960, 540), _detector.State.WindowSize);
        Assert.Equal(_detector.State.InitialWindowBounds, _detector.State.CurrentBounds);
    }

    [Fact]
    public void OpeningTheHandTooEarly_StartsOver()
    {
        Update(TimeSpan.FromSeconds(1.5), "Fist");
        Update(FrameTime, "Open Palm");
        Assert.Equal(0.0, _detector.State.HoldDurationSeconds);

        Update(TimeSpan.FromSeconds(1.5), "Fist");
        Assert.False(_detector.State.IsGrabbed);
    }

    [Fact]
    public void HeldWindow_FollowsTheHand()
    {
        Update(TimeSpan.FromSeconds(2.2), "Fist", 640);
        int startX = _detector.State.CurrentTargetX;

        Update(TimeSpan.FromSeconds(1), "Fist", 700);

        Assert.True(_detector.State.CurrentTargetX > startX);
    }

    [Fact]
    public void HeldWindow_IgnoresAShortInterruption_AndIsReleasedAfterALongerOne()
    {
        Update(TimeSpan.FromSeconds(2.2), "Fist");

        Update(TimeSpan.FromMilliseconds(60), "Open Palm");
        Assert.True(_detector.State.IsGrabbed);

        Update(TimeSpan.FromMilliseconds(200), "Open Palm");
        Assert.False(_detector.State.IsGrabbed);
    }

    [Fact]
    public void Reset_ReleasesTheWindow()
    {
        Update(TimeSpan.FromSeconds(2.2), "Fist");

        _detector.Reset();

        Assert.False(_detector.State.IsGrabbed);
        Assert.Equal(0.0, _detector.State.HoldDurationSeconds);
        Assert.Equal(IntPtr.Zero, _detector.State.TargetHwnd);
    }

    private void Update(TimeSpan duration, string gesture, float x = 640)
    {
        TrackedHand hand = new() { Gesture = gesture };
        hand.SmoothedLandmarks2D[9] = new Point2f(x, 360);

        for (TimeSpan elapsed = TimeSpan.Zero; elapsed < duration; elapsed += FrameTime)
        {
            _time.Advance(FrameTime);
            _detector.Update(hand, 1280, 720, _inputSink);
        }
    }
}
