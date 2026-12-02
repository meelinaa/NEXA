using System;
using NEXA.Application.Abstractions;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.Zoom;
using NEXA.Presentation.Overlays;
using OpenCvSharp;

namespace NEXA.Presentation.Gestures.Zoom;

/// <summary>
/// Zooms in or out when two pinching hands move apart or together. Windows gets Ctrl and the mouse wheel.
/// </summary>
/// <param name="inputSink">Sends the zoom to Windows.</param>
/// <param name="detector">Recognizes the two pinches.</param>
public sealed class PinchZoomController(IInputSink inputSink, PinchZoomDetector detector) : ISwitchableGesture, IHudStatusProvider
{
    private static readonly TimeSpan FeedbackDuration = TimeSpan.FromMilliseconds(500);
    private static readonly Scalar Color = new(255, 120, 200);

    /// <summary>
    /// Gets the detector.
    /// </summary>
    public PinchZoomDetector Detector { get; } = detector;

    /// <inheritdoc />
    public string Name => "PinchZoom";

    /// <inheritdoc />
    public char Key => 'Z';

    /// <inheritdoc />
    public string Description => "Toggle Zoom (Pinch with Both Hands)";

    /// <inheritdoc />
    public GesturePriority Priority => GesturePriority.TwoHands;

    /// <inheritdoc />
    public bool Enabled
    {
        get => Detector.Enabled;
        set => Detector.Enabled = value;
    }

    /// <inheritdoc />
    public bool IsEngaged => Detector.IsPinching;

    /// <inheritdoc />
    public void Process(FrameContext context)
    {
        int steps = Detector.Update(context.TrackedHands);
        if (steps != 0)
        {
            inputSink.Zoom(steps);
        }
    }

    /// <inheritdoc />
    public void Suspend()
    {
        Detector.Reset();
    }

    /// <inheritdoc />
    public void Render(FrameContext context)
    {
        if (!Detector.IsPinching)
        {
            return;
        }

        Point first = Detector.Points.First.ToPixel();
        Point second = Detector.Points.Second.ToPixel();
        int thickness = Detector.IsZooming ? 3 : 1;
        Cv2.Line(context.Frame, first, second, Color, thickness, LineTypes.AntiAlias);
        Cv2.Circle(context.Frame, first, 10, Color, -1, LineTypes.AntiAlias);
        Cv2.Circle(context.Frame, second, 10, Color, -1, LineTypes.AntiAlias);

        if (!Detector.IsZooming)
        {
            return;
        }

        string text = Detector.TotalSteps switch
        {
            > 0 => $"ZOOM IN +{Detector.TotalSteps}",
            < 0 => $"ZOOM OUT {Detector.TotalSteps}",
            _ => "ZOOM"
        };
        double scale = Detector.SinceLastZoom.TryGetProgress(FeedbackDuration, out float progress) ? 0.9 - 0.3 * progress : 0.6;
        Size size = OverlayText.GetSize(text, scale, 2);
        Point center = new((first.X + second.X) / 2, (first.Y + second.Y) / 2);
        OverlayText.Draw(context.Frame, text, new Point(center.X - size.Width / 2, center.Y - 24), scale, Color, 2);
    }

    /// <inheritdoc />
    public string GetStatusText()
    {
        string status = !Enabled ? "OFF (press Z)"
            : Detector.IsZooming ? $"Zooming ({Detector.TotalSteps:+0;-0;0})"
            : Detector.IsPinching ? "Hold both pinches"
            : "Ready (pinch with both hands)";
        return $"Zoom (Z): {status}";
    }

    /// <inheritdoc />
    public Scalar GetStatusColor()
    {
        return !Enabled ? new Scalar(160, 160, 160) : Detector.IsPinching ? Color : new Scalar(0, 255, 120);
    }
}
