using System;
using System.Drawing;

namespace NEXA.Domain.Gestures.WindowGrab;

/// <summary>
/// Docks a held window to the edges and corners of the monitor below the hand, and undocks it again.
/// <para>
/// Nothing is docked where two monitors touch. Otherwise, a window would get stuck there on its way to the next monitor.
/// </para>
/// </summary>
/// <param name="screens">The monitors that can be used.</param>
public class WindowSnapEngine(ScreenLayout screens)
{
    /// <summary>
    /// The hand or the center of the window has to be this close to an edge, as a share of the monitor size (5.0%).
    /// </summary>
    public const double SnapEdgeRatio = 0.05;

    /// <summary>
    /// To undock a window, both have to be further away from the edge than this, as a share of the monitor size (16.0%).
    /// </summary>
    public const double UnsnapRatio = 0.16;

    /// <summary>
    /// Docks or undocks the window.
    /// </summary>
    /// <param name="state">The state of the held window.</param>
    /// <param name="hand">The position of the hand on the desktop.</param>
    /// <param name="window">The position and size of the window without docking.</param>
    /// <returns>The new position of the window if it was undocked; otherwise, <c>null</c>.</returns>
    public Point? Update(WindowGrabState state, Point hand, Rectangle window)
    {
        // For each edge, the hand or the center of the window counts, whichever is closer. This must be the same for
        // docking and undocking. Otherwise, a window would undock again even if the hand does not move.
        Point center = new(window.X + window.Width / 2, window.Y + window.Height / 2);
        Rectangle reach = Rectangle.FromLTRB(
            Math.Min(hand.X, center.X), Math.Min(hand.Y, center.Y), Math.Max(hand.X, center.X), Math.Max(hand.Y, center.Y));

        Rectangle monitor = screens.GetMonitorAt(hand);
        if (!state.IsSnapped)
        {
            Dock(state, hand, reach, monitor);
            return null;
        }

        // At first, the window stays docked
        if (state.SnapLockTimer.Elapsed < WindowGrabState.SnapLockDuration ||
            (monitor == state.SnapMonitor && !IsAway(state, reach)))
        {
            return null;
        }

        return Undock(state, hand, monitor);
    }

    private void Dock(WindowGrabState state, Point hand, Rectangle reach, Rectangle monitor)
    {
        int marginX = (int)Math.Max(50.0, monitor.Width * SnapEdgeRatio);
        int marginY = (int)Math.Max(50.0, monitor.Height * SnapEdgeRatio);

        // The position of the hand on this monitor. The edges are only checked at this height and width.
        int x = Math.Clamp(hand.X, monitor.Left, monitor.Right - 1);
        int y = Math.Clamp(hand.Y, monitor.Top, monitor.Bottom - 1);

        bool isLeft = reach.Left <= monitor.Left + marginX && !screens.Contains(new Point(monitor.Left - 1, y));
        bool isRight = reach.Right >= monitor.Right - marginX && !screens.Contains(new Point(monitor.Right, y));
        bool isTop = reach.Top <= monitor.Top + marginY && !screens.Contains(new Point(x, monitor.Top - 1));
        bool isBottom = reach.Bottom >= monitor.Bottom - marginY && !screens.Contains(new Point(x, monitor.Bottom));

        WindowSnapType zone = (isLeft, isRight, isTop, isBottom) switch
        {
            (true, _, true, _) => WindowSnapType.TopLeftCorner,
            (_, true, true, _) => WindowSnapType.TopRightCorner,
            (true, _, _, true) => WindowSnapType.BottomLeftCorner,
            (_, true, _, true) => WindowSnapType.BottomRightCorner,
            (true, _, _, _) => WindowSnapType.LeftHalf,
            (_, true, _, _) => WindowSnapType.RightHalf,
            (_, _, true, _) => WindowSnapType.TopHalf,
            (_, _, _, true) => WindowSnapType.BottomHalf,
            _ => WindowSnapType.None
        };

        if (zone != WindowSnapType.None)
        {
            state.ActiveSnap = zone;
            state.SnapMonitor = monitor;
            state.SnapBounds = GetBounds(zone, monitor);
            state.SnapLockTimer.Restart();
        }
    }

    private static Rectangle GetBounds(WindowSnapType zone, Rectangle monitor)
    {
        int halfWidth = monitor.Width / 2;
        int halfHeight = monitor.Height / 2;
        int middleX = monitor.X + halfWidth;
        int middleY = monitor.Y + halfHeight;

        return zone switch
        {
            WindowSnapType.LeftHalf => new Rectangle(monitor.X, monitor.Y, halfWidth, monitor.Height),
            WindowSnapType.RightHalf => new Rectangle(middleX, monitor.Y, halfWidth, monitor.Height),
            WindowSnapType.TopHalf => new Rectangle(monitor.X, monitor.Y, monitor.Width, halfHeight),
            WindowSnapType.BottomHalf => new Rectangle(monitor.X, middleY, monitor.Width, halfHeight),
            WindowSnapType.TopLeftCorner => new Rectangle(monitor.X, monitor.Y, halfWidth, halfHeight),
            WindowSnapType.TopRightCorner => new Rectangle(middleX, monitor.Y, halfWidth, halfHeight),
            WindowSnapType.BottomLeftCorner => new Rectangle(monitor.X, middleY, halfWidth, halfHeight),
            WindowSnapType.BottomRightCorner => new Rectangle(middleX, middleY, halfWidth, halfHeight),
            _ => throw new ArgumentOutOfRangeException(nameof(zone), zone, "This is not a docking position.")
        };
    }

    private static bool IsAway(WindowGrabState state, Rectangle reach)
    {
        Rectangle monitor = state.SnapMonitor;
        int marginX = (int)Math.Max(120.0, monitor.Width * UnsnapRatio);
        int marginY = (int)Math.Max(120.0, monitor.Height * UnsnapRatio);

        bool isAwayFromLeft = reach.Left > monitor.Left + marginX;
        bool isAwayFromRight = reach.Right < monitor.Right - marginX;
        bool isAwayFromTop = reach.Top > monitor.Top + marginY;
        bool isAwayFromBottom = reach.Bottom < monitor.Bottom - marginY;

        return state.ActiveSnap switch
        {
            WindowSnapType.LeftHalf => isAwayFromLeft,
            WindowSnapType.RightHalf => isAwayFromRight,
            WindowSnapType.TopHalf => isAwayFromTop,
            WindowSnapType.BottomHalf => isAwayFromBottom,
            WindowSnapType.TopLeftCorner => isAwayFromLeft || isAwayFromTop,
            WindowSnapType.TopRightCorner => isAwayFromRight || isAwayFromTop,
            WindowSnapType.BottomLeftCorner => isAwayFromLeft || isAwayFromBottom,
            WindowSnapType.BottomRightCorner => isAwayFromRight || isAwayFromBottom,
            _ => false
        };
    }

    private static Point Undock(WindowGrabState state, Point hand, Rectangle monitor)
    {
        Size size = state.WindowSize.IsEmpty ? new Size(monitor.Width / 2, monitor.Height / 2) : state.WindowSize;

        state.ActiveSnap = WindowSnapType.None;
        state.SnapLockTimer.Reset();
        state.InitialWindowBounds = PlaceBelowHand(hand, size, monitor);
        state.InitialHandScreenX = hand.X;
        state.InitialHandScreenY = hand.Y;
        return state.InitialWindowBounds.Location;
    }

    /// <summary>
    /// Places a window so that the hand is in the middle of its title bar. The window stays on the monitor.
    /// </summary>
    /// <param name="hand">The position of the hand on the desktop.</param>
    /// <param name="size">The size of the window.</param>
    /// <param name="monitor">The area of the monitor.</param>
    /// <returns>The position and size of the window.</returns>
    internal static Rectangle PlaceBelowHand(Point hand, Size size, Rectangle monitor)
    {
        int x = Math.Clamp(hand.X - size.Width / 2, monitor.Left, Math.Max(monitor.Left, monitor.Right - size.Width));
        int y = Math.Clamp(hand.Y - 25, monitor.Top, Math.Max(monitor.Top, monitor.Bottom - size.Height));
        return new Rectangle(x, y, size.Width, size.Height);
    }
}
