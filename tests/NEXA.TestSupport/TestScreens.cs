using System.Drawing;
using NEXA.Domain.Gestures;

namespace NEXA.TestSupport;

/// <summary>
/// Creates screens for tests and benchmarks.
/// </summary>
public static class TestScreens
{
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
}
