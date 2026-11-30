using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using NEXA.Domain.Abstractions;

namespace NEXA.Domain.Gestures.MonitorThrow;

/// <summary>
/// Moves a window to the next monitor. It keeps its position and size relative to the monitor, and a maximized
/// window is maximized again.
/// </summary>
public static class MonitorTransfer
{
    private const int MinWidth = 320;
    private const int MinHeight = 240;

    /// <summary>
    /// At least this part of the window stays on the new monitor, so that it can still be reached.
    /// </summary>
    private const int MinVisibleSize = 120;

    /// <summary>
    /// Moves the window. After the last monitor, the first one follows.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="direction">The direction of the next monitor.</param>
    /// <param name="inputSink">Finds the monitors and changes the window.</param>
    /// <returns><c>false</c> if there is only one monitor, or if the window is minimized or no longer exists.</returns>
    public static bool Move(WindowId window, MonitorThrowDirection direction, IInputSink inputSink)
    {
        Rectangle[] monitors = inputSink.GetMonitors().OrderBy(monitor => monitor.X).ToArray();
        if (monitors.Length < 2 || inputSink.GetWindowInfo(window) is not { IsMinimized: false } info)
        {
            return false; // A minimized window would be restored at its old position, even after it was moved
        }

        int source = Array.IndexOf(monitors, GetMonitor(monitors, info.Area));
        int step = direction == MonitorThrowDirection.Right ? 1 : monitors.Length - 1;
        Rectangle target = monitors[(source + step) % monitors.Length];

        // The window stays maximized, but it also has to be restored to its normal size on the new monitor
        if (info.IsMaximized)
        {
            inputSink.RestoreWindow(window);
        }

        inputSink.SetWindowArea(window, Scale(info.RestoredArea, GetMonitor(monitors, info.RestoredArea), target));

        if (info.IsMaximized)
        {
            inputSink.MaximizeWindow(window);
        }

        inputSink.BringWindowToForeground(window);
        return true;
    }

    /// <summary>
    /// Finds the monitor that contains the center of an area, or the closest one.
    /// </summary>
    private static Rectangle GetMonitor(Rectangle[] monitors, Rectangle area)
    {
        Point center = new(area.X + area.Width / 2, area.Y + area.Height / 2);
        return monitors.MinBy(monitor => ScreenLayout.GetSquaredDistance(monitor, center));
    }

    /// <summary>
    /// Returns the same relative position and size on another monitor.
    /// </summary>
    private static Rectangle Scale(Rectangle area, Rectangle source, Rectangle target)
    {
        double scaleX = (double)target.Width / source.Width;
        double scaleY = (double)target.Height / source.Height;

        int width = Math.Clamp((int)Math.Round(area.Width * scaleX), Math.Min(MinWidth, target.Width), target.Width);
        int height = Math.Clamp((int)Math.Round(area.Height * scaleY), Math.Min(MinHeight, target.Height), target.Height);
        int x = target.X + (int)Math.Round((area.X - source.X) * scaleX);
        int y = target.Y + (int)Math.Round((area.Y - source.Y) * scaleY);

        return new Rectangle(
            Math.Clamp(x, target.Left, target.Right - Math.Min(width, MinVisibleSize)),
            Math.Clamp(y, target.Top, target.Bottom - Math.Min(height, MinVisibleSize)),
            width,
            height);
    }
}
