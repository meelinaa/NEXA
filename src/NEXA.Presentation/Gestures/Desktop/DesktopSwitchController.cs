using System;
using NEXA.Application.Abstractions;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.Desktop;
using NEXA.Presentation.Overlays;
using OpenCvSharp;

namespace NEXA.Presentation.Gestures.Desktop;

/// <summary>
/// Switches the virtual desktop of Windows when three fingers swipe sideways.
/// </summary>
/// <param name="inputSink">Sends the keys to Windows.</param>
/// <param name="detector">Recognizes the swipe.</param>
public sealed class DesktopSwitchController(IInputSink inputSink, DesktopSwipeDetector detector) : ISwitchableGesture, IHudStatusProvider
{
    private static readonly TimeSpan FeedbackDuration = TimeSpan.FromMilliseconds(600);
    private static readonly Scalar Color = new(255, 200, 80);

    /// <summary>
    /// Gets the detector.
    /// </summary>
    public DesktopSwipeDetector Detector { get; } = detector;

    /// <inheritdoc />
    public string Name => "DesktopSwitch";

    /// <inheritdoc />
    public char Key => 'D';

    /// <inheritdoc />
    public string Description => "Toggle Virtual Desktop Switching (Three-Finger Swipe)";

    /// <inheritdoc />
    public GesturePriority Priority => GesturePriority.OneHand;

    /// <inheritdoc />
    public bool Enabled
    {
        get => Detector.Enabled;
        set => Detector.Enabled = value;
    }

    /// <inheritdoc />
    public bool IsEngaged => Detector.IsThreeFingers;

    /// <inheritdoc />
    public void Process(FrameContext context)
    {
        if (Detector.Update(context.PrimaryHand) is { } direction)
        {
            inputSink.SwitchDesktop(direction == DesktopDirection.Right);
        }
    }

    /// <inheritdoc />
    public void Suspend()
    {
        Detector.Suspend();
    }

    /// <inheritdoc />
    public void Render(FrameContext context)
    {
        if (Detector.LastDirection is not { } direction || !Detector.SinceLastSwitch.TryGetProgress(FeedbackDuration, out float progress))
        {
            return;
        }

        Point center = Detector.LastPosition.ToPixel();
        int sign = direction == DesktopDirection.Right ? 1 : -1;
        int length = 60 + (int)(progress * 60);
        Cv2.ArrowedLine(context.Frame, center, new Point(center.X + sign * length, center.Y), Color, 4, LineTypes.AntiAlias, 0, 0.3);
        string text = direction == DesktopDirection.Right ? "DESKTOP ON THE RIGHT" : "DESKTOP ON THE LEFT";
        Size size = OverlayText.GetSize(text, 0.6, 2);
        OverlayText.Draw(context.Frame, text, new Point(center.X - size.Width / 2, center.Y - 30), 0.6, Color, 2);
    }

    /// <inheritdoc />
    public string GetStatusText()
    {
        string status = !Enabled ? "OFF (press D)"
            : Detector.IsThreeFingers ? "Swipe sideways"
            : "Ready (three fingers)";
        return $"Desktops (D): {status}";
    }

    /// <inheritdoc />
    public Scalar GetStatusColor()
    {
        return !Enabled ? new Scalar(160, 160, 160) : Detector.IsThreeFingers ? Color : new Scalar(0, 255, 120);
    }
}
