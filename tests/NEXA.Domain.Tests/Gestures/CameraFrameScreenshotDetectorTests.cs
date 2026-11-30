using System;
using System.Drawing;
using System.Linq;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.TwoHand;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="CameraFrameScreenshotDetector"/>. Both hands form an L and together a frame.
/// </summary>
public class CameraFrameScreenshotDetectorTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly TwoHandGestureState _state;

    public CameraFrameScreenshotDetectorTests()
    {
        _state = new TwoHandGestureState(_time);
    }

    // It is enough if one of the four possible pairs of fingertips touches.
    [Theory]
    [InlineData(8, 8)]
    [InlineData(4, 4)]
    [InlineData(8, 4)]
    [InlineData(4, 8)]
    public void EveryPairOfFingertips_TakesAScreenshot(int firstTip, int secondTip)
    {
        TrackedHand first = HandPoses.Create(HandPose.L, 400, 400);
        TrackedHand second = HandPoses.Create(HandPose.L, 400, 400, rotation: 90);
        MoveTipTo(second, secondTip, first.SmoothedLandmarks2D[firstTip], awayX: 74);

        // Make sure that only this pair touches
        Assert.Equal([(firstTip, secondTip)], GetTouchingTips(first, second));

        Assert.False(Update(first, second));
        _time.Advance(TimeSpan.FromSeconds(2));
        Assert.True(Update(first, second));
        Assert.False(Update(first, second)); // Blocked for two seconds
    }

    // Every fingertip is on a different side of the frame, so a missing one would change it.
    [Fact]
    public void TheFrame_ContainsAllFourFingertips()
    {
        TrackedHand first = new() { Gesture = HandGesture.L };
        first.SmoothedLandmarks2D[4] = new Vector2(100, 300);
        first.SmoothedLandmarks2D[8] = new Vector2(250, 120);
        TrackedHand second = new() { Gesture = HandGesture.L };
        second.SmoothedLandmarks2D[4] = new Vector2(420, 310);
        second.SmoothedLandmarks2D[8] = new Vector2(300, 480);

        CameraFrameScreenshotDetector.Update(first, second, _state, avgPalmSize: 100);
        Assert.Equal(RectangleF.FromLTRB(100, 120, 420, 480), _state.LiveCameraFrameRect);

        CameraFrameScreenshotDetector.Update(second, first, _state, avgPalmSize: 100);
        Assert.Equal(RectangleF.FromLTRB(100, 120, 420, 480), _state.LiveCameraFrameRect);
    }

    [Fact]
    public void TheFrame_IsNeverSmallerThan20Pixels()
    {
        TrackedHand hand = new() { Gesture = HandGesture.L };
        hand.SmoothedLandmarks2D[4] = new Vector2(100, 300);
        hand.SmoothedLandmarks2D[8] = new Vector2(105, 310);

        CameraFrameScreenshotDetector.Update(hand, hand, _state, avgPalmSize: 100);

        Assert.Equal(new RectangleF(100, 300, 20, 20), _state.LiveCameraFrameRect);
    }

    [Theory]
    [InlineData(40f, 0.74, true)]
    [InlineData(250f, 0.74, true)]
    [InlineData(40f, 0.76, false)]
    [InlineData(250f, 0.76, false)]
    public void TheSizeOfTheHands_DoesNotMatter(float size, double distance, bool isTouching)
    {
        TrackedHand first = HandPoses.Create(HandPose.L, 400, 400, size);
        TrackedHand second = HandPoses.Create(HandPose.L, 400, 400, size, rotation: 90);
        MoveTipTo(second, 8, first.SmoothedLandmarks2D[8], awayX: (float)(distance * size));

        CameraFrameScreenshotDetector.Update(first, second, _state, avgPalmSize: size);

        Assert.Equal(isTouching, _state.ScreenshotHoldTimer.IsRunning);
    }

    [Fact]
    public void FingertipsThatAreTooFarApart_DoNothing()
    {
        TrackedHand first = HandPoses.Create(HandPose.L, 300, 400);
        TrackedHand second = HandPoses.Create(HandPose.L, 900, 400);

        Assert.False(Update(first, second));
        _time.Advance(TimeSpan.FromSeconds(5));
        Assert.False(Update(first, second));

        Assert.True(_state.IsCameraFrameActive); // The frame is shown, but there is no countdown
        Assert.False(_state.ScreenshotHoldTimer.IsRunning);
    }

    // A peace sign used to count as an L.
    [Theory]
    [InlineData(HandPose.Open)]
    [InlineData(HandPose.Fist)]
    [InlineData(HandPose.Peace)]
    [InlineData(HandPose.Pointing)]
    public void OtherPoses_AreNoFrame(HandPose pose)
    {
        Update(HandPoses.Create(HandPose.L, 400), HandPoses.Create(pose, 450));

        Assert.False(_state.IsCameraFrameActive);
    }

    // Single frames can be recognized incorrectly.
    [Fact]
    public void AShortInterruption_DoesNotStopTheCountdown()
    {
        Assert.False(UpdateFrame());
        _time.Advance(TimeSpan.FromSeconds(1.9));
        Assert.False(UpdateFrame());

        _time.Advance(TimeSpan.FromSeconds(0.05));
        Assert.False(UpdateFrame(HandPose.HalfClosed));
        Assert.True(_state.IsCameraFrameActive);

        _time.Advance(TimeSpan.FromSeconds(0.05));
        Assert.True(UpdateFrame());
    }

    [Fact]
    public void ALongerInterruption_StopsTheCountdown()
    {
        Assert.False(UpdateFrame());
        _time.Advance(TimeSpan.FromSeconds(1.8));
        Assert.False(UpdateFrame());

        _time.Advance(TimeSpan.FromSeconds(0.2));
        Assert.False(UpdateFrame(HandPose.HalfClosed));
        Assert.False(_state.IsCameraFrameActive);

        Assert.False(UpdateFrame());
    }

    private bool UpdateFrame(HandPose pose = HandPose.L)
    {
        return Update(HandPoses.Create(pose, 560), HandPoses.Create(HandPose.L, 600));
    }

    private bool Update(TrackedHand first, TrackedHand second)
    {
        return CameraFrameScreenshotDetector.Update(first, second, _state, avgPalmSize: 100);
    }

    /// <summary>
    /// Moves the whole hand so that one of its fingertips is next to the given position.
    /// </summary>
    private static void MoveTipTo(TrackedHand hand, int tip, Vector2 position, float awayX)
    {
        Vector2 offset = position - hand.SmoothedLandmarks2D[tip] + new Vector2(awayX, 0);
        for (int i = 0; i < hand.SmoothedLandmarks2D.Length; i++)
        {
            hand.SmoothedLandmarks2D[i] += offset;
        }
    }

    private static (int, int)[] GetTouchingTips(TrackedHand first, TrackedHand second)
    {
        return (from a in new[] { 4, 8 }
                from b in new[] { 4, 8 }
                where Distance(first.SmoothedLandmarks2D[a], second.SmoothedLandmarks2D[b]) <= 75
                select (a, b)).ToArray();
    }

    private static double Distance(Vector2 a, Vector2 b)
    {
        return Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));
    }
}
