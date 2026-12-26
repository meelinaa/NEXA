using System.Drawing;

namespace NEXA.Domain.Abstractions;

/// <summary>
/// Describes a window of another program.
/// </summary>
/// <param name="Title">The title.</param>
/// <param name="Area">The current position and size on the desktop.</param>
/// <param name="RestoredArea">The position and size without maximizing or minimizing. Otherwise the same as the area.</param>
/// <param name="IsMaximized">Whether the window is maximized.</param>
/// <param name="IsMinimized">Whether the window is minimized, so that it is not visible.</param>
public sealed record WindowInfo(
    string Title, Rectangle Area, Rectangle RestoredArea, bool IsMaximized, bool IsMinimized = false);
