using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using NEXA.Application.Abstractions;
using NEXA.Application.Gestures;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.AwayLock;
using NEXA.Domain.Gestures.Desktop;
using NEXA.Domain.Gestures.Media;
using NEXA.Domain.Gestures.Mouse;
using NEXA.Presentation.Gestures.AwayLock;
using NEXA.Presentation.Gestures.Desktop;
using NEXA.Presentation.Gestures.Drawing;
using NEXA.Presentation.Gestures.Media;
using NEXA.Presentation.Gestures.Presentation;
using NEXA.Presentation.Gestures.Zoom;
using NEXA.Presentation.Overlays;
using OpenCvSharp;
using Point = OpenCvSharp.Point;
using Rect = OpenCvSharp.Rect;

namespace NEXA.Engine;

/// <summary>
/// Shows the feedback of the gestures directly on the desktop: at the mouse pointer, or in the middle of the screen.
/// <para>
/// <b>Off by default:</b> It is switched on in <c>appsettings.json</c> or with the key O. Without anything to show,
/// the window on the desktop is hidden.
/// </para>
/// </summary>
/// <param name="overlay">Shows the image on the desktop.</param>
/// <param name="controllers">All gestures.</param>
/// <param name="emergencyStop">Stops all gestures.</param>
/// <param name="inputSink">Tells where the monitors are.</param>
public sealed class DesktopFeedback(
    IDesktopOverlay overlay,
    NexaControllerBundle controllers,
    EmergencyStop emergencyStop,
    IInputSink inputSink)
{
    private static readonly Scalar Cyan = new(255, 220, 0);
    private static readonly Scalar Green = new(120, 255, 0);
    private static readonly Scalar Orange = new(60, 180, 255);
    private static readonly Scalar Red = new(60, 60, 235);
    private static readonly TimeSpan ShortFeedback = TimeSpan.FromMilliseconds(600);

    private bool _isShown;

    /// <summary>
    /// Gets or sets a value indicating whether the feedback is shown on the desktop.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Shows the current feedback on the desktop, or hides the window if there is nothing to show.
    /// </summary>
    public void Update()
    {
        // The light dot of a presentation and the drawing are always shown, because they only exist on the screen
        IReadOnlyList<DesktopShape> shapes = Enabled ? Build() : [.. BuildAlwaysShown()];
        if (shapes.Count == 0)
        {
            if (_isShown)
            {
                overlay.Show(null, 0, 0);
                _isShown = false;
            }

            return;
        }

        Rect bounds = DesktopShapeRenderer.GetBounds(shapes);
        using Mat image = DesktopShapeRenderer.Render(shapes, bounds);
        overlay.Show(image, bounds.X, bounds.Y);
        _isShown = true;
    }

    /// <summary>
    /// Collects the shapes for the current state of the gestures, in screen pixels.
    /// </summary>
    /// <returns>The shapes, or an empty list.</returns>
    public IReadOnlyList<DesktopShape> Build()
    {
        Point center = GetScreenCenter();
        if (emergencyStop.IsActive)
        {
            return [new DesktopLabel(center.X, 60, "NEXA STOPPED - press P to continue", 0.9, Red)];
        }

        List<DesktopShape> shapes = [.. BuildAlwaysShown()];
        AddPointer(shapes);
        AddCenter(shapes, center);
        return shapes;
    }

    private IEnumerable<DesktopShape> BuildAlwaysShown()
    {
        if (controllers.ExtraGestures.OfType<DrawingController>().FirstOrDefault() is { Enabled: true } drawing)
        {
            foreach (IReadOnlyList<(int X, int Y)> line in drawing.GetScreenLines())
            {
                yield return new DesktopLine(line, 5, DrawingController.LineColor);
            }
        }

        if (controllers.ExtraGestures.OfType<PresentationController>().FirstOrDefault() is { LightDotOnScreen: { } dot })
        {
            yield return new DesktopDot(dot.X, dot.Y, 12, Red);
        }
    }

    private void AddPointer(List<DesktopShape> shapes)
    {
        if (controllers.Mouse.CursorPosition is not { } cursor)
        {
            return;
        }

        DwellClickState dwell = controllers.Mouse.DwellState;
        PinchButtonDetector buttons = controllers.Mouse.Buttons;
        if (buttons.IsDragging)
        {
            shapes.Add(new DesktopDot(cursor.X, cursor.Y, 10, Orange));
            shapes.Add(new DesktopLabel(cursor.X + 60, cursor.Y + 30, "DRAG", 0.6, Orange));
        }
        else if (buttons.DragProgress > 0f)
        {
            shapes.Add(new DesktopRing(cursor.X, cursor.Y, 20, buttons.DragProgress, Orange));
        }
        else if (dwell.IsHovering && dwell.HoverProgress > 0.05)
        {
            shapes.Add(new DesktopRing(cursor.X, cursor.Y, 26, (float)dwell.HoverProgress, dwell.HoverProgress > 0.7 ? Green : Cyan));
        }

        string? click = buttons.SinceLastAction.IsWithin(ShortFeedback) ? buttons.LastAction switch
        {
            MouseButtonAction.Click => "CLICK",
            MouseButtonAction.DoubleClick => "DOUBLE CLICK",
            MouseButtonAction.RightClick => "RIGHT CLICK",
            MouseButtonAction.Release => "DROP",
            _ => null
        } : dwell.SinceLastClick.IsWithin(ShortFeedback) ? "CLICK" : null;

        if (click != null)
        {
            shapes.Add(new DesktopLabel(cursor.X, cursor.Y - 50, click, 0.6, Cyan));
        }

    }

    // While zooming, the pointer is not used, so the zoom appears in the middle of the screen
    private void AddCenter(List<DesktopShape> shapes, Point center)
    {
        foreach (ISwitchableGesture gesture in controllers.ExtraGestures)
        {
            switch (gesture)
            {
                case PinchZoomController { Detector.IsZooming: true } zoom:
                    string text = zoom.Detector.TotalSteps switch
                    {
                        > 0 => $"ZOOM IN +{zoom.Detector.TotalSteps}",
                        < 0 => $"ZOOM OUT {zoom.Detector.TotalSteps}",
                        _ => "ZOOM"
                    };
                    shapes.Add(new DesktopLabel(center.X, center.Y, text, 1.0, Orange));
                    break;
                case DesktopSwitchController { Detector.LastDirection: { } direction } desktop
                    when desktop.Detector.SinceLastSwitch.IsWithin(ShortFeedback):
                    bool right = direction == DesktopDirection.Right;
                    shapes.Add(new DesktopArrow(center.X, center.Y, 160, right, Cyan));
                    shapes.Add(new DesktopLabel(center.X, center.Y + 60, right ? "DESKTOP ON THE RIGHT" : "DESKTOP ON THE LEFT", 0.8, Cyan));
                    break;
                case TrackSkipController { Detector.LastSkip: { } skip } track
                    when track.Detector.SinceLastSkip.IsWithin(ShortFeedback):
                    shapes.Add(new DesktopLabel(center.X, center.Y, skip == TrackDirection.Next ? "NEXT TITLE >>" : "<< PREVIOUS TITLE", 0.9, Cyan));
                    break;
                case AwayLockController { Detector.State: AwayState.Countdown } away:
                    shapes.Add(new DesktopLabel(center.X, center.Y, $"LOCKING IN {Math.Ceiling(away.Detector.Remaining.TotalSeconds):0} S", 1.4, Orange));
                    break;
            }
        }
    }

    private Point GetScreenCenter()
    {
        IReadOnlyList<Rectangle> monitors = inputSink.GetMonitors();
        Rectangle primary = monitors.Count > 0 ? monitors[0] : new Rectangle(0, 0, 1920, 1080);
        return new Point(primary.X + primary.Width / 2, primary.Y + primary.Height / 2);
    }
}
