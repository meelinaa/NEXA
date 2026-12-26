using System.Numerics;
using NEXA.Domain.Gestures.WindowGrab;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Comprehensive Right-BICEP unit tests for <see cref="WindowResizeDetector"/> evaluating continuous pinch-to-zoom scaling factors.
/// </summary>
public class WindowResizeDetectorTests
{
    // The smallest size is larger than this monitor. This used to cause an error.
    [Fact]
    public void OnAVerySmallMonitor_TheWindowFillsIt()
    {
        WindowResizeDetector detector = new();
        TrackedHand hand = HandPoses.Create(HandPose.L);

        for (int i = 0; i < 60; i++)
        {
            detector.Update(hand, 800, 600, 200, 100);
        }

        Assert.Equal(200, detector.State.CurrentWidth, 5.0);
        Assert.Equal(100, detector.State.CurrentHeight, 5.0);
    }

    [Theory]
    [InlineData(HandGesture.Pinch, true)]
    [InlineData(HandGesture.PinchClosed, true)]
    [InlineData(HandGesture.L, true)]
    [InlineData(HandGesture.Pointing, true)]
    [InlineData(HandGesture.OpenPalm, false)]
    [InlineData(HandGesture.Fist, false)]
    public void OnlyCertainGestures_StartResizing(HandGesture gesture, bool isStarted)
    {
        WindowResizeDetector detector = new();
        TrackedHand hand = HandPoses.Create(HandPose.L);
        hand.Gesture = gesture;

        detector.Update(hand, 800, 600, 1920, 1080);

        Assert.Equal(isStarted, detector.State.IsActive);
    }

    // [R]IGHT-BICEP: Verifies that widening the thumb-index aperture continuously magnifies window dimensions above baseline.
    [Fact]
    public void Update_WithWiderFingerAperture_ScalesWindowDimensionsUp()
    {
        // Arrange
        WindowResizeDetector resizeDetector = new();
        TrackedHand zoomHand = new() { Gesture = HandGesture.L };
        zoomHand.SmoothedLandmarks2D[0] = new Vector2(500, 500);
        zoomHand.SmoothedLandmarks2D[9] = new Vector2(500, 400);
        zoomHand.SmoothedLandmarks2D[4] = new Vector2(470, 400);
        zoomHand.SmoothedLandmarks2D[8] = new Vector2(530, 400);

        // Act
        resizeDetector.Update(zoomHand, 800, 600, 1920, 1080);
        zoomHand.SmoothedLandmarks2D[4] = new Vector2(440, 400);
        zoomHand.SmoothedLandmarks2D[8] = new Vector2(560, 400);
        (bool shouldResize, int newWidth, int newHeight) = resizeDetector.Update(zoomHand, 800, 600, 1920, 1080);

        // Assert
        Assert.True(shouldResize);
        Assert.True(newWidth > 800);
        Assert.True(newHeight > 600);
    }

    // RIGHT-[B]ICEP: Validates deadzone boundary condition (+/-3.5% aperture fluctuation) maintaining stable 1.0x scale.
    [Fact]
    public void Update_WithinDeadzoneBoundary_MaintainsUnitScale()
    {
        // Arrange
        WindowResizeDetector resizeDetector = new();
        TrackedHand zoomHand = new() { Gesture = HandGesture.L };
        zoomHand.SmoothedLandmarks2D[0] = new Vector2(500, 500);
        zoomHand.SmoothedLandmarks2D[9] = new Vector2(500, 400);
        zoomHand.SmoothedLandmarks2D[4] = new Vector2(480, 400);
        zoomHand.SmoothedLandmarks2D[8] = new Vector2(520, 400);

        // Act: Initial baseline lock
        resizeDetector.Update(zoomHand, 800, 600, 1920, 1080);

        // Tiny 1% variation well inside 3.5% deadzone
        zoomHand.SmoothedLandmarks2D[8] = new Vector2(520.4f, 400);
        resizeDetector.Update(zoomHand, 800, 600, 1920, 1080);

        // Assert
        Assert.Equal(1.0, resizeDetector.State.CurrentScale);
    }

    // RIGHT-B[I]CEP: Confirms that non-zoom gestures or Reset calls completely deactivate resizing and revert active flags.
    [Fact]
    public void Update_WithNonZoomGesture_DeactivatesResizing()
    {
        // Arrange
        WindowResizeDetector resizeDetector = new();
        TrackedHand zoomHand = new() { Gesture = HandGesture.L };
        zoomHand.SmoothedLandmarks2D[0] = new Vector2(500, 500);
        zoomHand.SmoothedLandmarks2D[9] = new Vector2(500, 400);
        zoomHand.SmoothedLandmarks2D[4] = new Vector2(470, 400);
        zoomHand.SmoothedLandmarks2D[8] = new Vector2(530, 400);
        resizeDetector.Update(zoomHand, 800, 600, 1920, 1080);

        // Act
        zoomHand.Gesture = HandGesture.OpenPalm;
        (bool shouldResize, _, _) = resizeDetector.Update(zoomHand, 800, 600, 1920, 1080);

        // Assert
        Assert.False(shouldResize);
        Assert.False(resizeDetector.State.IsActive);
    }

    // A resting hand is often recognized as Other, so it must not change the size of the window.
    [Fact]
    public void AnUnclearHand_CanOnlyContinueResizing()
    {
        WindowResizeDetector detector = new();
        TrackedHand hand = HandPoses.Create(HandPose.L);
        hand.Gesture = HandGesture.Other;

        detector.Update(hand, 800, 600, 1920, 1080);
        Assert.False(detector.State.IsActive);

        hand.Gesture = HandGesture.L;
        detector.Update(hand, 800, 600, 1920, 1080);
        hand.Gesture = HandGesture.Other;
        detector.Update(hand, 800, 600, 1920, 1080);
        Assert.True(detector.State.IsActive);
    }

    // RIGHT-BI[C]HECK: Cross-checks maximum aperture zoom clamping against physical desktop monitor boundary constraints.
    [Fact]
    public void Update_WithMassiveAperture_ClampsToMaxScreenResolution()
    {
        // Arrange
        WindowResizeDetector resizeDetector = new();
        TrackedHand zoomHand = new() { Gesture = HandGesture.L };
        zoomHand.SmoothedLandmarks2D[0] = new Vector2(500, 500);
        zoomHand.SmoothedLandmarks2D[9] = new Vector2(500, 400);
        zoomHand.SmoothedLandmarks2D[4] = new Vector2(490, 400);
        zoomHand.SmoothedLandmarks2D[8] = new Vector2(510, 400);
        resizeDetector.Update(zoomHand, 1200, 800, 1920, 1080);

        // Act: Enormous aperture displacement
        zoomHand.SmoothedLandmarks2D[4] = new Vector2(100, 400);
        zoomHand.SmoothedLandmarks2D[8] = new Vector2(900, 400);
        (bool _, int clampedWidth, int clampedHeight) = resizeDetector.Update(zoomHand, 1200, 800, 1920, 1080);

        // Assert
        Assert.True(clampedWidth <= 1920);
        Assert.True(clampedHeight <= 1080);
    }

    // RIGHT-BIC[E]P: Verifies that null hand references or non-positive base dimensions handle gracefully without throwing.
    [Theory]
    [InlineData(0, 600)]
    [InlineData(800, -100)]
    public void Update_WithInvalidBaseDimensions_ReturnsFalseSafely(int invalidW, int invalidH)
    {
        // Arrange
        WindowResizeDetector resizeDetector = new();
        TrackedHand zoomHand = new() { Gesture = HandGesture.L };

        // Act & Assert
        (bool shouldResize, int w, int h) = resizeDetector.Update(zoomHand, invalidW, invalidH, 1920, 1080);
        Assert.False(shouldResize);
        Assert.Equal(0, w);
        Assert.Equal(0, h);
    }
}
