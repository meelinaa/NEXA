using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NEXA.Application.Abstractions;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures;
using NEXA.Domain.Gestures.Drawing;
using NEXA.Presentation.Overlays;
using OpenCvSharp;

namespace NEXA.Presentation.Gestures.Drawing;

/// <summary>
/// The drawing mode: a pinch draws on the screen, and an open hand held still erases everything. It is off by default.
/// <para>
/// <b>Only drawing:</b> While the mode is on and a hand is visible, the other gestures wait, so that the pinch draws
/// instead of clicking. Clicks of the real mouse still reach the program below.
/// </para>
/// </summary>
/// <param name="drawing">Collects the lines.</param>
/// <param name="mapper">Converts camera pixels into screen pixels, like for the mouse pointer.</param>
public sealed class DrawingController(AirDrawing drawing, ScreenCoordinateMapper mapper) : ISwitchableGesture, IHudStatusProvider
{
    /// <summary>
    /// The color of the lines as blue, green and red.
    /// </summary>
    public static readonly Scalar LineColor = new(60, 220, 255);

    private (int Width, int Height) _frameSize = (1280, 720);
    private bool _handVisible;

    /// <summary>
    /// Gets the drawing.
    /// </summary>
    public AirDrawing Drawing { get; } = drawing;

    /// <inheritdoc />
    public string Name => "Drawing";

    /// <inheritdoc />
    public char Key => 'Y';

    /// <inheritdoc />
    public string Description => "Toggle Drawing Mode (Pinch Draws, Open Hand Erases)";

    /// <inheritdoc />
    public GesturePriority Priority => GesturePriority.Exclusive;

    /// <inheritdoc />
    public bool Enabled { get; set; }

    /// <inheritdoc />
    public bool IsEngaged => Enabled && _handVisible;

    /// <summary>
    /// Returns the lines in screen pixels.
    /// </summary>
    /// <returns>One list of points for each line.</returns>
    public IReadOnlyList<IReadOnlyList<(int X, int Y)>> GetScreenLines()
    {
        return [.. Drawing.Lines.Select(line => (IReadOnlyList<(int X, int Y)>)[.. line.Select(ToScreen)])];
    }

    /// <inheritdoc />
    public void Process(FrameContext context)
    {
        _frameSize = (context.FrameWidth, context.FrameHeight);
        _handVisible = context.PrimaryHand != null;
        Drawing.Update(context.PrimaryHand);
    }

    /// <inheritdoc />
    public void Suspend()
    {
        _handVisible = false;
        Drawing.Suspend();
    }

    /// <inheritdoc />
    public void Render(FrameContext context)
    {
        if (!Enabled)
        {
            return;
        }

        foreach (IReadOnlyList<Vector2> line in Drawing.Lines)
        {
            Point[] points = [.. line.Select(point => point.ToPixel())];
            Cv2.Polylines(context.Frame, [points], false, LineColor, 4, LineTypes.AntiAlias);
        }

        if (context.PrimaryHand is { } hand && Drawing.EraseProgress > 0f && Drawing.Lines.Count > 0)
        {
            Cv2.Ellipse(context.Frame, hand.PalmCenter.ToPixel(), new Size(40, 40), -90, 0, 360 * Drawing.EraseProgress,
                new Scalar(80, 80, 255), 4, LineTypes.AntiAlias);
        }
    }

    /// <inheritdoc />
    public string GetStatusText()
    {
        string status = !Enabled ? "OFF (press Y)"
            : Drawing.IsDrawing ? "Drawing"
            : $"On (pinch draws, open hand erases), {Drawing.Lines.Count} lines";
        return $"Drawing (Y): {status}";
    }

    /// <inheritdoc />
    public Scalar GetStatusColor()
    {
        return !Enabled ? new Scalar(160, 160, 160) : LineColor;
    }

    private (int X, int Y) ToScreen(Vector2 point)
    {
        (double x, double y) = mapper.MapToScreen(point.X, point.Y, _frameSize.Width, _frameSize.Height);
        return ((int)Math.Round(x), (int)Math.Round(y));
    }
}
