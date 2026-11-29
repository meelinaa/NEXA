using System;
using System.Drawing;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures;
using NEXA.Domain.Gestures.WindowGrab;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Comprehensive Right-BICEP unit tests for <see cref="WindowSnapEngine"/> 8-zone docking calculations.
/// </summary>
public class WindowSnapEngineTests
{
    // [R]IGHT-BICEP: Verifies that dragging a window to the top-left screen corner engages TopLeftCorner 1/4 screen snap docking.
    [Fact]
    public void Update_WhenMovedToTopLeftCorner_SnapsToQuarterScreenTopLeft()
    {
        // Arrange
        WindowGrabDetector detector = new(ScreenLayout.CreateSingle(1920, 1080));
        IInputSink inputSink = new FakeInputSink();

        detector.State.IsGrabbed = true;
        detector.State.TargetWindow = new WindowId(999);
        detector.State.InitialWindowBounds = new Rectangle(400, 300, 960, 540);
        detector.State.WindowSize = new Size(800, 600);
        detector.State.InitialHandScreenX = 500;
        detector.State.InitialHandScreenY = 400;

        TrackedHand cornerHand = new() { Gesture = HandGesture.Fist };
        cornerHand.SmoothedLandmarks2D[9] = new Vector2(1280 * 0.15f, 720 * 0.15f);

        // Act
        detector.Update(cornerHand, 1280, 720, inputSink);

        // Assert
        Assert.Equal(WindowSnapType.TopLeftCorner, detector.State.ActiveSnap);
        Assert.Equal(960, detector.State.SnapBounds.Width);
        Assert.Equal(540, detector.State.SnapBounds.Height);
    }

    // RIGHT-[B]ICEP: Validates threshold boundary condition where hand coordinate is on the exact snap margin boundary.
    [Fact]
    public void ProcessSnapping_ExactThresholdBoundary_EngagesSnap()
    {
        // Arrange
        WindowSnapEngine engine = new(ScreenLayout.CreateSingle(1920, 1080));
        WindowGrabState state = new(TimeProvider.System);

        // Act
        engine.Update(state, new Point(20, 540), new Rectangle(20, 540, 960, 540));

        // Assert
        Assert.True(state.IsSnapped);
        Assert.Equal(WindowSnapType.LeftHalf, state.ActiveSnap);
    }

    // RIGHT-B[I]CEP: Confirms that moving the hand away from snap edge after lock duration fully inverts and un-docks back to floating state.
    [Fact]
    public void SnapToCorner_AndUndock_RevertsToPreSnapFloatingState()
    {
        // Arrange
        FakeTimeProvider time = new();
        WindowGrabDetector detector = new(ScreenLayout.CreateSingle(1920, 1080), time: time);
        IInputSink inputSink = new FakeInputSink();

        detector.State.IsGrabbed = true;
        detector.State.TargetWindow = new WindowId(999);
        detector.State.InitialWindowBounds = new Rectangle(400, 300, 960, 540);
        detector.State.WindowSize = new Size(800, 600);
        detector.State.InitialHandScreenX = 500;
        detector.State.InitialHandScreenY = 400;

        TrackedHand hand = new() { Gesture = HandGesture.Fist };
        hand.SmoothedLandmarks2D[9] = new Vector2(1280 * 0.15f, 720 * 0.15f);
        detector.Update(hand, 1280, 720, inputSink);

        // Act
        time.Advance(TimeSpan.FromMilliseconds(310));
        hand.SmoothedLandmarks2D[9] = new Vector2(1280 * 0.50f, 720 * 0.50f);
        detector.Update(hand, 1280, 720, inputSink);

        // Assert
        Assert.Equal(WindowSnapType.None, detector.State.ActiveSnap);
        Assert.False(detector.State.IsSnapped);
        Assert.Equal(800, detector.State.InitialWindowBounds.Width);
        Assert.Equal(600, detector.State.InitialWindowBounds.Height);
    }

    // RIGHT-BI[C]HECK: Cross-checks right-half snap bounds calculating exact 50% split width and full screen height.
    [Fact]
    public void ProcessSnapping_RightHalf_CalculatesExactHalfScreenDimensions()
    {
        // Arrange
        WindowSnapEngine engine = new(ScreenLayout.CreateSingle(2560, 1440));
        WindowGrabState state = new(TimeProvider.System);

        // Act
        engine.Update(state, new Point(2550, 720), new Rectangle(2550, 720, 1000, 600));

        // Assert
        Assert.Equal(WindowSnapType.RightHalf, state.ActiveSnap);
        Assert.Equal(1280, state.SnapBounds.X);
        Assert.Equal(0, state.SnapBounds.Y);
        Assert.Equal(1280, state.SnapBounds.Width);
        Assert.Equal(1440, state.SnapBounds.Height);
    }

    // RIGHT-BIC[E]P: Verifies that passing uninitialized or zero window dimensions does not throw exceptions.
    [Fact]
    public void ProcessSnapping_WithZeroDimensions_HandlesSafelyWithoutException()
    {
        // Arrange
        WindowSnapEngine engine = new(ScreenLayout.CreateSingle(1920, 1080));
        WindowGrabState state = new(TimeProvider.System);

        // Act & Assert
        engine.Update(state, new Point(0, 0), default);
        Assert.True(state.IsSnapped);
    }
}
