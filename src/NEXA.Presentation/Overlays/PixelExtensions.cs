using System;
using System.Numerics;
using OpenCvSharp;

namespace NEXA.Presentation.Overlays;

/// <summary>
/// Converts positions so that OpenCV can draw them.
/// </summary>
internal static class PixelExtensions
{
    /// <summary>
    /// Returns the pixel that is closest to a position.
    /// </summary>
    /// <param name="position">The position.</param>
    /// <returns>The pixel.</returns>
    public static Point ToPixel(this Vector2 position)
    {
        return new Point((int)Math.Round(position.X), (int)Math.Round(position.Y));
    }
}
