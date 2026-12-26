using System;
using System.Drawing;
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
    private readonly ScreenLayout _screens;

    /// <summary>
    /// Initializes a new instance of the <see cref="WindowResizeCoordinator"/> class.
    /// </summary>
    /// <param name="screens">The monitors that can be used.</param>
    /// <param name="resizeDetector">Optional custom resize detector.</param>
    public WindowResizeCoordinator(ScreenLayout screens, WindowResizeDetector? resizeDetector = null)
    {
        _screens = screens;
        Detector = resizeDetector ?? new WindowResizeDetector();
    }

    /// <summary>
    /// Gets the internal window resize detector.
    /// </summary>
    public WindowResizeDetector Detector { get; }

    /// <summary>
    /// Gets the internal window resize state machine.
    /// </summary>
    public WindowResizeState State => Detector.State;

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
            Detector.Reset();
            return grabState.SnapBounds;
        }

        if (secondaryHand == null)
        {
            Detector.Reset();
        }
        else
        {
            // Only a corner of the window may be on another monitor
            Size initialSize = grabState.InitialWindowBounds.Size;
            Point center = new(targetX + initialSize.Width / 2, targetY + initialSize.Height / 2);
            UpdateSize(grabState, secondaryHand, _screens.GetMonitorAt(center));
        }

        // The window grows and shrinks around its center. The starting point of the drag must not change here.
        // Otherwise, the previous hand movement would be added again on every frame and the window would drift.
        Size size = grabState.WindowSize;
        int x = targetX + (grabState.InitialWindowBounds.Width - size.Width) / 2;
        int y = targetY + (grabState.InitialWindowBounds.Height - size.Height) / 2;

        Rectangle area = _screens.Area;
        return new Rectangle(
            Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - size.Width)),
            Math.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom - size.Height)),
            size.Width,
            size.Height);
    }

    /// <summary>
    /// Resets the resize detector.
    /// </summary>
    public void Reset()
    {
        Detector.Reset();
    }

    private void UpdateSize(WindowGrabState grabState, TrackedHand secondaryHand, Rectangle monitor)
    {
        (bool shouldResize, int newWidth, int newHeight) = Detector.Update(
            secondaryHand,
            grabState.WindowSize.Width,
            grabState.WindowSize.Height,
            monitor.Width,
            monitor.Height);

        if (shouldResize && newWidth > 0 && newHeight > 0)
        {
            grabState.WindowSize = new Size(newWidth, newHeight);
        }
    }
}
