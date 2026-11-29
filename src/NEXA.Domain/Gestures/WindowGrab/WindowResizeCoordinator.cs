using System;
using System.Drawing;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures.WindowGrab;

/// <summary>
/// Domain coordinator managing dual-hand pinch-zoom continuous resizing calculations, center-anchored positioning, and monitor boundary clamping.
/// <para>
/// <b>What it is:</b> Secondary-hand window scaling coordinator.
/// </para>
/// </summary>
public class WindowResizeCoordinator
{
    private readonly WindowResizeDetector _resizeDetector;
    private readonly int _screenWidth;
    private readonly int _screenHeight;

    /// <summary>
    /// Gets the internal window resize detector.
    /// </summary>
    public WindowResizeDetector Detector => _resizeDetector;

    /// <summary>
    /// Gets the internal window resize state machine.
    /// </summary>
    public WindowResizeState State => _resizeDetector.State;

    /// <summary>
    /// Initializes a new instance of the <see cref="WindowResizeCoordinator"/> class using display resolution from an input sink.
    /// </summary>
    /// <param name="inputSink">Optional input sink to query screen resolution.</param>
    /// <param name="resizeDetector">Optional custom resize detector.</param>
    public WindowResizeCoordinator(
        IInputSink? inputSink = null,
        WindowResizeDetector? resizeDetector = null)
    {
        if (inputSink != null)
        {
            (int width, int height) = inputSink.GetScreenResolution();
            _screenWidth = width > 0 ? width : 1920;
            _screenHeight = height > 0 ? height : 1080;
        }
        else
        {
            _screenWidth = 1920;
            _screenHeight = 1080;
        }
        _resizeDetector = resizeDetector ?? new WindowResizeDetector();
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="WindowResizeCoordinator"/> class with explicit monitor dimensions.
    /// </summary>
    /// <param name="screenWidth">Monitor display width in pixels.</param>
    /// <param name="screenHeight">Monitor display height in pixels.</param>
    /// <param name="resizeDetector">Optional custom resize detector.</param>
    public WindowResizeCoordinator(
        int screenWidth,
        int screenHeight,
        WindowResizeDetector? resizeDetector = null)
    {
        _screenWidth = screenWidth > 0 ? screenWidth : 1920;
        _screenHeight = screenHeight > 0 ? screenHeight : 1080;
        _resizeDetector = resizeDetector ?? new WindowResizeDetector();
    }

    /// <summary>
    /// Updates the size of a held window with the second hand and calculates its position on the desktop.
    /// </summary>
    /// <param name="grabState">The state of the held window.</param>
    /// <param name="secondaryHand">The second hand, which changes the size, or <c>null</c>.</param>
    /// <param name="targetX">The dragged X position of the window in its initial size.</param>
    /// <param name="targetY">The dragged Y position of the window in its initial size.</param>
    /// <returns>The new position and size of the window.</returns>
    public Rectangle Update(WindowGrabState grabState, TrackedHand? secondaryHand, int targetX, int targetY)
    {
        if (grabState.IsSnapped)
        {
            _resizeDetector.Reset();
            return grabState.SnapBounds;
        }

        if (secondaryHand == null)
        {
            _resizeDetector.Reset();
        }
        else
        {
            UpdateSize(grabState, secondaryHand);
        }

        // The window grows and shrinks around its center. The starting point of the drag must not change here.
        // Otherwise, the previous hand movement would be added again on every frame and the window would drift.
        Size size = grabState.WindowSize;
        int x = targetX + (grabState.InitialWindowBounds.Width - size.Width) / 2;
        int y = targetY + (grabState.InitialWindowBounds.Height - size.Height) / 2;

        return new Rectangle(
            Math.Clamp(x, 0, Math.Max(0, _screenWidth - size.Width)),
            Math.Clamp(y, 0, Math.Max(0, _screenHeight - size.Height)),
            size.Width,
            size.Height);
    }

    /// <summary>
    /// Resets the resize detector.
    /// </summary>
    public void Reset()
    {
        _resizeDetector.Reset();
    }

    private void UpdateSize(WindowGrabState grabState, TrackedHand secondaryHand)
    {
        (bool shouldResize, int newWidth, int newHeight) = _resizeDetector.Update(
            secondaryHand,
            grabState.WindowSize.Width,
            grabState.WindowSize.Height,
            _screenWidth,
            _screenHeight);

        if (shouldResize && newWidth > 0 && newHeight > 0)
        {
            grabState.WindowSize = new Size(newWidth, newHeight);
        }
    }
}
