using System;
using System.Threading;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.MonitorThrow;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="MonitorThrowDetector"/> evaluating edge-on hand posture and cross-display swipe kinematics.
/// </summary>
public class MonitorThrowDetectorTests
{
    [Fact]
    public void EdgeOnHand_SwipedRight_TriggersMonitorThrow()
    {
        FakeTimeProvider time = new();
        MonitorThrowDetector testThrowDetector = new(time);
        FakeInputSink inputSink = new();
        inputSink.LastFocusedHwnd = new IntPtr(12345);

        TrackedHand bladeHand = new() { Gesture = HandGesture.OpenPalm };
        bladeHand.SmoothedLandmarks2D[0] = new Point2f(500, 500);
        bladeHand.SmoothedLandmarks2D[9] = new Point2f(500, 400);
        bladeHand.SmoothedLandmarks2D[5] = new Point2f(515, 410);
        bladeHand.SmoothedLandmarks2D[17] = new Point2f(535, 410);

        testThrowDetector.Update(bladeHand, inputSink);
        time.Advance(TimeSpan.FromMilliseconds(30));
        bladeHand.SmoothedLandmarks2D[9] = new Point2f(540, 400);
        testThrowDetector.Update(bladeHand, inputSink);
        time.Advance(TimeSpan.FromMilliseconds(30));
        bladeHand.SmoothedLandmarks2D[9] = new Point2f(590, 400);
        MonitorThrowDecision? throwDecision = testThrowDetector.Update(bladeHand, inputSink);

        Assert.NotNull(throwDecision);
        Assert.Equal(MonitorThrowDirection.Right, throwDecision.Direction);
    }

    // Otherwise, this gesture would block all others until the program ends.
    [Fact]
    public void WithoutFocusedWindow_TheHandDoesNotCountAsEdgeOn()
    {
        MonitorThrowDetector detector = new(new FakeTimeProvider());
        FakeInputSink inputSink = new() { LastFocusedHwnd = new IntPtr(12345) };
        TrackedHand bladeHand = new() { Gesture = HandGesture.OpenPalm };
        bladeHand.SmoothedLandmarks2D[0] = new Point2f(500, 500);
        bladeHand.SmoothedLandmarks2D[9] = new Point2f(500, 400);
        bladeHand.SmoothedLandmarks2D[5] = new Point2f(515, 410);
        bladeHand.SmoothedLandmarks2D[17] = new Point2f(535, 410);
        detector.Update(bladeHand, inputSink);
        Assert.True(detector.State.IsEdgeOnPosture);

        inputSink.LastFocusedHwnd = IntPtr.Zero;
        detector.Update(bladeHand, inputSink);

        Assert.False(detector.State.IsEdgeOnPosture);
    }
}
