using System;
using System.Collections.Generic;
using System.Linq;
using OpenCvSharp;

namespace NEXA.Presentation.Overlays;

/// <summary>
/// A shape that NEXA shows directly on the desktop, in screen pixels. It is one of these five shapes. If a new shape
/// is added, the compiler reports every <c>switch</c> expression that does not draw it yet.
/// </summary>
public union DesktopShape(DesktopRing, DesktopDot, DesktopLabel, DesktopArrow, DesktopLine);

/// <summary>
/// A ring around a point. Only the given part is drawn, starting at the top.
/// </summary>
/// <param name="X">The horizontal position of the center.</param>
/// <param name="Y">The vertical position of the center.</param>
/// <param name="Radius">The radius.</param>
/// <param name="Progress">The part of the ring from 0 to 1.</param>
/// <param name="Color">The color as blue, green and red.</param>
public sealed record DesktopRing(int X, int Y, int Radius, float Progress, Scalar Color);

/// <summary>
/// A filled circle.
/// </summary>
/// <param name="X">The horizontal position of the center.</param>
/// <param name="Y">The vertical position of the center.</param>
/// <param name="Radius">The radius.</param>
/// <param name="Color">The color as blue, green and red.</param>
public sealed record DesktopDot(int X, int Y, int Radius, Scalar Color);

/// <summary>
/// A text on a dark background, so that it can be read on any window.
/// </summary>
/// <param name="X">The horizontal position of the center.</param>
/// <param name="Y">The vertical position of the center.</param>
/// <param name="Text">The text.</param>
/// <param name="Scale">The size of the font, 1 is about 22 pixels high.</param>
/// <param name="Color">The color as blue, green and red.</param>
public sealed record DesktopLabel(int X, int Y, string Text, double Scale, Scalar Color);

/// <summary>
/// A horizontal arrow.
/// </summary>
/// <param name="X">The horizontal position of the start.</param>
/// <param name="Y">The vertical position.</param>
/// <param name="Length">The length.</param>
/// <param name="ToTheRight">Whether the arrow points to the right.</param>
/// <param name="Color">The color as blue, green and red.</param>
public sealed record DesktopArrow(int X, int Y, int Length, bool ToTheRight, Scalar Color);

/// <summary>
/// A line through several points, for example a line drawn in the air.
/// </summary>
/// <param name="Points">The points in screen pixels.</param>
/// <param name="Thickness">The thickness in pixels.</param>
/// <param name="Color">The color as blue, green and red.</param>
public sealed record DesktopLine(IReadOnlyList<(int X, int Y)> Points, int Thickness, Scalar Color);

/// <summary>
/// Draws desktop shapes into an image with transparency, as Windows needs it for a window that lies over the desktop.
/// </summary>
public static class DesktopShapeRenderer
{
    private const int Margin = 8;
    private const int LabelPadding = 8;
    private static readonly Scalar LabelBackground = new(20, 20, 24, 200);

    /// <summary>
    /// Returns the screen area that contains all shapes.
    /// </summary>
    /// <param name="shapes">The shapes.</param>
    /// <returns>The area, or an empty area without shapes.</returns>
    public static Rect GetBounds(IReadOnlyList<DesktopShape> shapes)
    {
        Rect? bounds = null;
        foreach (DesktopShape shape in shapes)
        {
            Rect area = GetArea(shape);
            bounds = bounds is { } known ? known | area : area;
        }

        return bounds ?? default;
    }

    /// <summary>
    /// Draws the shapes. The colors are multiplied with the transparency, as Windows expects it.
    /// </summary>
    /// <param name="shapes">The shapes in screen pixels.</param>
    /// <param name="bounds">The screen area of the image, usually from <see cref="GetBounds"/>.</param>
    /// <returns>An image with four channels: blue, green, red and the opacity.</returns>
    public static Mat Render(IReadOnlyList<DesktopShape> shapes, Rect bounds)
    {
        Mat image = new(Math.Max(1, bounds.Height), Math.Max(1, bounds.Width), MatType.CV_8UC4, Scalar.All(0));
        foreach (DesktopShape shape in shapes)
        {
            Draw(image, shape, bounds.Location);
        }

        return image;
    }

    private static Rect GetArea(DesktopShape shape)
    {
        Rect area = shape switch
        {
            DesktopRing ring => new Rect(ring.X - ring.Radius, ring.Y - ring.Radius, 2 * ring.Radius, 2 * ring.Radius),
            DesktopDot dot => new Rect(dot.X - dot.Radius, dot.Y - dot.Radius, 2 * dot.Radius, 2 * dot.Radius),
            DesktopLabel label => GetLabelArea(label),
            DesktopArrow arrow => new Rect(arrow.ToTheRight ? arrow.X : arrow.X - arrow.Length, arrow.Y - 16, arrow.Length, 32),
            DesktopLine line => GetLineArea(line)
        };

        return new Rect(area.X - Margin, area.Y - Margin, area.Width + 2 * Margin, area.Height + 2 * Margin);
    }

    private static Rect GetLineArea(DesktopLine line)
    {
        if (line.Points.Count == 0)
        {
            return default;
        }

        int left = line.Points.Min(point => point.X);
        int top = line.Points.Min(point => point.Y);
        int width = line.Points.Max(point => point.X) - left;
        int height = line.Points.Max(point => point.Y) - top;
        return new Rect(left - line.Thickness, top - line.Thickness, width + 2 * line.Thickness, height + 2 * line.Thickness);
    }

    private static Rect GetLabelArea(DesktopLabel label)
    {
        Size size = OverlayText.GetSize(label.Text, label.Scale, 2);
        return new Rect(
            label.X - size.Width / 2 - LabelPadding,
            label.Y - size.Height / 2 - LabelPadding,
            size.Width + 2 * LabelPadding,
            size.Height + 2 * LabelPadding);
    }

    // Drawing on a transparent image with smooth edges multiplies the colors with the opacity on its own
    private static void Draw(Mat image, DesktopShape shape, Point offset)
    {
        switch (shape)
        {
            case DesktopRing ring:
                Cv2.Ellipse(image, new Point(ring.X - offset.X, ring.Y - offset.Y), new Size(ring.Radius, ring.Radius), -90, 0,
                    360 * Math.Clamp(ring.Progress, 0f, 1f), Opaque(ring.Color), 4, LineTypes.AntiAlias);
                break;
            case DesktopDot dot:
                Cv2.Circle(image, new Point(dot.X - offset.X, dot.Y - offset.Y), dot.Radius, Opaque(dot.Color), -1, LineTypes.AntiAlias);
                break;
            case DesktopLabel label:
                Rect area = GetLabelArea(label);
                Rect local = new(area.X - offset.X, area.Y - offset.Y, area.Width, area.Height);
                Cv2.Rectangle(image, local, Premultiply(LabelBackground), -1);
                Size size = OverlayText.GetSize(label.Text, label.Scale, 2);
                OverlayText.Draw(image, label.Text, new Point(local.X + LabelPadding, local.Y + LabelPadding + size.Height),
                    label.Scale, Opaque(label.Color), 2);
                break;
            case DesktopLine line when line.Points.Count > 0:
                Point[] points = [.. line.Points.Select(point => new Point(point.X - offset.X, point.Y - offset.Y))];
                Cv2.Polylines(image, [points], false, Opaque(line.Color), line.Thickness, LineTypes.AntiAlias);
                break;
            case DesktopArrow arrow:
                Point start = new(arrow.X - offset.X, arrow.Y - offset.Y);
                Point end = new(start.X + (arrow.ToTheRight ? arrow.Length : -arrow.Length), start.Y);
                Cv2.ArrowedLine(image, start, end, Opaque(arrow.Color), 6, LineTypes.AntiAlias, 0, 0.3);
                break;
        }
    }

    private static Scalar Opaque(Scalar color) => new(color.Val0, color.Val1, color.Val2, 255);

    private static Scalar Premultiply(Scalar color)
    {
        double alpha = color.Val3 / 255.0;
        return new Scalar(color.Val0 * alpha, color.Val1 * alpha, color.Val2 * alpha, color.Val3);
    }
}
