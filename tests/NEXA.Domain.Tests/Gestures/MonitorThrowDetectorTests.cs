using System;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.MonitorThrow;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="MonitorThrowDetector"/> evaluating edge-on hand posture and cross-display swipe kinematics.
/// </summary>
public class MonitorThrowDetectorTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly FakeInputSink _inputSink = new() { LastFocusedWindow = new WindowId(12345) };
    private readonly MonitorThrowDetector _detector;

    public MonitorThrowDetectorTests()
    {
        _detector = new MonitorThrowDetector(_time);
    }

    [Theory]
    [InlineData(45f, MonitorThrowDirection.Right)]
    [InlineData(-45f, MonitorThrowDirection.Left)]
    public void SwipingTheEdgeOfTheHand_ThrowsTheWindow(float movement, MonitorThrowDirection expected)
    {
        Assert.Null(Update(HandPose.EdgeOn, 500));
        Assert.Null(Update(HandPose.EdgeOn, 500 + movement));
        Assert.Null(_detector.State.LastDirection);

        Assert.Equal(expected, Update(HandPose.EdgeOn, 500 + 2 * movement)?.Direction);
        Assert.Equal(expected, _detector.State.LastDirection);
    }

    // Within 250 ms, there are 9 frames with 8 movements of the given length.
    [Theory]
    [InlineData(40f, 0.070, 0.0, true)]
    [InlineData(250f, 0.070, 0.0, true)]
    [InlineData(40f, 0.068, 0.0, false)]
    [InlineData(250f, 0.068, 0.0, false)]
    [InlineData(40f, 0.070, 0.055, true)]
    [InlineData(250f, 0.070, 0.055, true)]
    [InlineData(40f, 0.070, 0.057, false)]
    [InlineData(250f, 0.070, 0.057, false)]
    public void TheSizeOfTheHand_DoesNotMatter(float size, double moveX, double moveY, bool isThrow)
    {
        double palmSize = HandPoses.Create(HandPose.EdgeOn, size: size).PalmSize;
        bool hasThrown = false;

        for (int i = 0; i < 12; i++)
        {
            float x = (float)(500 + i * moveX * palmSize);
            float y = (float)(300 + i * moveY * palmSize);
            hasThrown |= Update(HandPoses.Create(HandPose.EdgeOn, x, y, size)) != null;
        }

        Assert.Equal(isThrow, hasThrown);
    }

    // A fist or a half-closed hand also looks narrow from the side.
    [Theory]
    [InlineData(HandPose.Fist)]
    [InlineData(HandPose.Claw)]
    public void AClosedHand_DoesNotThrowTheWindow(HandPose pose)
    {
        for (int i = 0; i < 5; i++)
        {
            TrackedHand hand = HandPoses.Create(pose, 500 + 45 * i);
            MakeNarrow(hand);

            Assert.Null(Update(hand));
            Assert.False(_detector.State.IsEdgeOnPosture);
        }
    }

    [Fact]
    public void AClosedPinch_DoesNotThrowTheWindow()
    {
        for (int i = 0; i < 5; i++)
        {
            TrackedHand hand = HandPoses.Create(HandPose.EdgeOn, 500 + 45 * i);
            hand.Gesture = HandGesture.PinchClosed;

            Assert.Null(Update(hand));
            Assert.False(_detector.State.IsEdgeOnPosture);
        }
    }

    // Otherwise, this gesture would block all others until the program ends.
    [Fact]
    public void WithoutFocusedWindow_TheHandDoesNotCountAsEdgeOn()
    {
        Update(HandPose.EdgeOn, 500);
        Assert.True(_detector.State.IsEdgeOnPosture);

        _inputSink.LastFocusedWindow = null;
        Update(HandPose.EdgeOn, 500);

        Assert.False(_detector.State.IsEdgeOnPosture);
    }

    private static void MakeNarrow(TrackedHand hand)
    {
        float center = hand.SmoothedLandmarks2D[9].X;
        for (int i = 0; i < hand.SmoothedLandmarks2D.Length; i++)
        {
            Vector2 point = hand.SmoothedLandmarks2D[i];
            hand.SmoothedLandmarks2D[i] = new Vector2(center + (point.X - center) * 0.2f, point.Y);
        }

        hand.Gesture = HandGestureClassifier.Classify(hand);
    }

    private MonitorThrowDecision? Update(HandPose pose, float x)
    {
        return Update(HandPoses.Create(pose, x));
    }

    private MonitorThrowDecision? Update(TrackedHand hand)
    {
        _time.Advance(TimeSpan.FromMilliseconds(30));
        return _detector.Update(hand, _inputSink);
    }
}
