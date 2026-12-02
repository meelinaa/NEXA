using System;
using NEXA.Application.Abstractions;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.Media;
using NEXA.Presentation.Overlays;
using OpenCvSharp;

namespace NEXA.Presentation.Gestures.Media;

/// <summary>
/// Plays the next or the previous title when the thumb of a fist points to the side.
/// </summary>
/// <param name="inputSink">Sends the media keys to Windows.</param>
/// <param name="detector">Recognizes the tilted thumb.</param>
public sealed class TrackSkipController(IInputSink inputSink, TrackSkipDetector detector) : ISwitchableGesture, IHudStatusProvider
{
    private static readonly TimeSpan FeedbackDuration = TimeSpan.FromMilliseconds(700);
    private static readonly Scalar Color = new(80, 220, 255);

    /// <summary>
    /// Gets the detector.
    /// </summary>
    public TrackSkipDetector Detector { get; } = detector;

    /// <inheritdoc />
    public string Name => "TrackSkip";

    /// <inheritdoc />
    public char Key => 'N';

    /// <inheritdoc />
    public string Description => "Toggle Next/Previous Title (Thumb to the Side)";

    /// <inheritdoc />
    public GesturePriority Priority => GesturePriority.OneHand;

    /// <inheritdoc />
    public bool Enabled
    {
        get => Detector.Enabled;
        set => Detector.Enabled = value;
    }

    /// <inheritdoc />
    public bool IsEngaged => Detector.CurrentDirection != null;

    /// <inheritdoc />
    public void Process(FrameContext context)
    {
        if (Detector.Update(context.PrimaryHand) is { } direction)
        {
            inputSink.SkipTrack(direction == TrackDirection.Next);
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
        Point tip = Detector.ThumbTip.ToPixel();
        if (Detector.Progress > 0f)
        {
            Cv2.Ellipse(context.Frame, tip, new Size(28, 28), -90, 0, 360 * Detector.Progress, Color, 4, LineTypes.AntiAlias);
        }

        if (Detector.LastSkip is not { } direction || !Detector.SinceLastSkip.TryGetProgress(FeedbackDuration, out _))
        {
            return;
        }

        DrawSkipSymbol(context.Frame, tip, direction);
        string text = direction == TrackDirection.Next ? "NEXT TITLE" : "PREVIOUS TITLE";
        Size size = OverlayText.GetSize(text, 0.6, 2);
        OverlayText.Draw(context.Frame, text, new Point(tip.X - size.Width / 2, tip.Y - 40), 0.6, Color, 2);
    }

    /// <inheritdoc />
    public string GetStatusText()
    {
        string status = !Enabled ? "OFF (press N)"
            : Detector.CurrentDirection == TrackDirection.Next ? "Next title"
            : Detector.CurrentDirection == TrackDirection.Previous ? "Previous title"
            : "Ready (thumb to the side)";
        return $"Titles (N): {status}";
    }

    /// <inheritdoc />
    public Scalar GetStatusColor()
    {
        return !Enabled ? new Scalar(160, 160, 160) : Detector.CurrentDirection != null ? Color : new Scalar(0, 255, 120);
    }

    // Two triangles and a bar, like the symbol on a media key
    private static void DrawSkipSymbol(Mat frame, Point tip, TrackDirection direction)
    {
        int sign = direction == TrackDirection.Next ? 1 : -1;
        Point center = new(tip.X + sign * 60, tip.Y);
        for (int i = 0; i < 2; i++)
        {
            int left = center.X - sign * 24 + sign * i * 18;
            Point[] triangle = [new(left, center.Y - 14), new(left, center.Y + 14), new(left + sign * 18, center.Y)];
            Cv2.FillConvexPoly(frame, triangle, Color, LineTypes.AntiAlias);
        }

        int bar = center.X + sign * 14;
        Cv2.Rectangle(frame, new Point(bar, center.Y - 14), new Point(bar + sign * 4, center.Y + 14), Color, -1);
    }
}
