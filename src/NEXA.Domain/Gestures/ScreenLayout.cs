using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using NEXA.Domain.Timing;

namespace NEXA.Domain.Gestures;

/// <summary>
/// The monitors that the pointer and held windows can use. Monitors to the left of or above the primary monitor
/// have negative coordinates.
/// <para>
/// The monitors are read again every few seconds. NEXA therefore notices when one is connected or removed, or when
/// the resolution changes.
/// </para>
/// </summary>
public sealed class ScreenLayout
{
    /// <summary>
    /// The monitors are read again after this time.
    /// </summary>
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(2);

    /// <summary>
    /// This monitor is used if none is known.
    /// </summary>
    public static readonly Rectangle DefaultMonitor = new(0, 0, 1920, 1080);

    private readonly Func<IReadOnlyList<Rectangle>> _getMonitors;
    private readonly bool _useAllMonitors;
    private readonly GestureTimer _sinceRefresh;
    private Rectangle[] _monitors = [];
    private Rectangle _area;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScreenLayout"/> class.
    /// </summary>
    /// <param name="getMonitors">Returns the areas of all monitors. The primary monitor starts at 0/0.</param>
    /// <param name="useAllMonitors">Whether to use all monitors or only the primary one.</param>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    public ScreenLayout(Func<IReadOnlyList<Rectangle>> getMonitors, bool useAllMonitors = false, TimeProvider? time = null)
    {
        _getMonitors = getMonitors;
        _useAllMonitors = useAllMonitors;
        _sinceRefresh = new GestureTimer(time ?? TimeProvider.System);
    }

    /// <summary>
    /// Gets the smallest area that contains all usable monitors. Between monitors with different sizes, it can also
    /// contain parts that do not belong to any monitor.
    /// </summary>
    public Rectangle Area
    {
        get
        {
            RefreshIfNeeded();
            return _area;
        }
    }

    /// <summary>
    /// Creates a layout with a single monitor that never changes.
    /// </summary>
    /// <param name="width">The width of the monitor in pixels.</param>
    /// <param name="height">The height of the monitor in pixels.</param>
    /// <returns>The layout.</returns>
    public static ScreenLayout CreateSingle(int width, int height)
    {
        Rectangle[] monitors = [new(0, 0, width, height)];
        return new ScreenLayout(() => monitors);
    }

    /// <summary>
    /// Returns whether a usable monitor contains the position.
    /// </summary>
    /// <param name="position">The position on the desktop.</param>
    /// <returns><c>true</c> if there is a usable monitor.</returns>
    public bool Contains(Point position)
    {
        RefreshIfNeeded();
        return Array.Exists(_monitors, monitor => monitor.Contains(position));
    }

    /// <summary>
    /// Finds the usable monitor at a position.
    /// </summary>
    /// <param name="position">The position on the desktop.</param>
    /// <returns>The area of the monitor. If there is none at this position, the closest monitor is returned.</returns>
    public Rectangle GetMonitorAt(Point position)
    {
        RefreshIfNeeded();
        return _monitors.MinBy(monitor => GetSquaredDistance(monitor, position));
    }

    /// <summary>
    /// Calculates how far a position is outside of an area.
    /// </summary>
    /// <param name="area">The area.</param>
    /// <param name="position">The position.</param>
    /// <returns>The squared distance in pixels, or 0 if the position is inside.</returns>
    internal static long GetSquaredDistance(Rectangle area, Point position)
    {
        long x = position.X - Math.Clamp(position.X, area.Left, area.Right - 1);
        long y = position.Y - Math.Clamp(position.Y, area.Top, area.Bottom - 1);
        return x * x + y * y;
    }

    private void RefreshIfNeeded()
    {
        if (_sinceRefresh.IsWithin(RefreshInterval))
        {
            return;
        }

        _sinceRefresh.Restart();

        Rectangle[] monitors = _getMonitors().Where(monitor => monitor is { Width: > 0, Height: > 0 }).ToArray();
        if (monitors.Length == 0)
        {
            monitors = [DefaultMonitor];
        }

        if (!_useAllMonitors)
        {
            int primary = Array.FindIndex(monitors, monitor => monitor.Location == Point.Empty);
            monitors = [monitors[Math.Max(0, primary)]];
        }

        _monitors = monitors;
        _area = monitors.Aggregate(Rectangle.Union);
    }
}
