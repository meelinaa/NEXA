using System;
using NEXA.Application.Abstractions;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.AwayLock;
using NEXA.Presentation.Overlays;
using OpenCvSharp;

namespace NEXA.Presentation.Gestures.AwayLock;

/// <summary>
/// Locks the PC when nobody has been in front of it for a while, after a visible countdown. It is off by default.
/// <para>
/// <b>Not a hand gesture:</b> It never takes over the hands, so it never blocks another gesture, and it also works
/// while NEXA sleeps.
/// </para>
/// </summary>
/// <param name="inputSink">Locks the PC.</param>
/// <param name="activity">Tells when the mouse or the keyboard was used last.</param>
/// <param name="detector">Decides when nobody is there.</param>
public sealed class AwayLockController(IInputSink inputSink, IUserActivity activity, AwayLockDetector detector)
    : ISwitchableGesture, IHudStatusProvider
{
    /// <summary>
    /// The smallest standard deviation of the brightness in an image with content. A covered camera is far below it.
    /// </summary>
    public const double MinContrast = 6.0;

    private static readonly Scalar Color = new(80, 160, 255);

    /// <summary>
    /// Gets the detector.
    /// </summary>
    public AwayLockDetector Detector { get; } = detector;

    /// <inheritdoc />
    public string Name => "AwayLock";

    /// <inheritdoc />
    public char Key => 'A';

    /// <inheritdoc />
    public string Description => "Toggle Lock When Away (No Face, Hand or Input)";

    /// <inheritdoc />
    public GesturePriority Priority => GesturePriority.Exclusive;

    /// <inheritdoc />
    public bool Enabled
    {
        get => Detector.Enabled;
        set => Detector.Enabled = value;
    }

    /// <inheritdoc />
    public bool IsEngaged => false;

    /// <inheritdoc />
    public bool WorksWhileAsleep => true;

    /// <summary>
    /// Checks whether an image shows something. A black, white or covered camera shows a nearly uniform image.
    /// </summary>
    /// <param name="frame">The camera image.</param>
    /// <returns><c>true</c> if the image has enough contrast.</returns>
    public static bool HasContent(Mat frame)
    {
        using Mat small = new();
        Cv2.Resize(frame, small, new Size(32, 18), 0, 0, InterpolationFlags.Area);
        using Mat gray = small.Channels() == 1 ? small.Clone() : small.CvtColor(ColorConversionCodes.BGR2GRAY);
        Cv2.MeanStdDev(gray, out _, out Scalar deviation);
        return deviation.Val0 >= MinContrast;
    }

    /// <inheritdoc />
    public void Process(FrameContext context)
    {
        bool someoneVisible = context.PrimaryFace != null || context.TrackedHands.Count > 0;
        bool hasContent = someoneVisible || HasContent(context.Frame);
        TimeSpan idleTime = someoneVisible ? TimeSpan.Zero : activity.IdleTime;

        if (Detector.Update(someoneVisible, hasContent, idleTime))
        {
            inputSink.LockWorkstation();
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
        if (Detector.State != AwayState.Countdown)
        {
            return;
        }

        Mat frame = context.Frame;
        Rect band = new(0, frame.Height / 2 - 70, frame.Width, 140);
        TranslucentBox.Fill(frame, band, new Scalar(20, 20, 40), 0.75);

        string title = $"LOCKING IN {Math.Ceiling(Detector.Remaining.TotalSeconds):0} S";
        Size titleSize = OverlayText.GetSize(title, 1.2, 3);
        OverlayText.Draw(frame, title, new Point((frame.Width - titleSize.Width) / 2, band.Y + 55), 1.2, Color, 3);

        const string Hint = "Look at the camera, show a hand or move the mouse to stay";
        Size hintSize = OverlayText.GetSize(Hint, 0.55, 1);
        OverlayText.Draw(frame, Hint, new Point((frame.Width - hintSize.Width) / 2, band.Y + 90), 0.55, Scalar.White, 1);

        double left = Math.Clamp(Detector.Remaining / Detector.Countdown, 0, 1);
        int width = (int)((frame.Width - 200) * left);
        Cv2.Rectangle(frame, new Rect(100, band.Y + 110, width, 10), Color, -1);
    }

    /// <inheritdoc />
    public string GetStatusText()
    {
        string status = !Enabled ? "OFF (press A)" : Detector.State switch
        {
            AwayState.Away => $"Nobody there for {Detector.AwayFor.TotalSeconds:0} s",
            AwayState.Countdown => $"Locking in {Math.Ceiling(Detector.Remaining.TotalSeconds):0} s",
            AwayState.Locked => "Locked, waiting for you",
            _ => $"Ready (locks after {Detector.AwayTime.TotalSeconds:0} s away)"
        };
        return $"Away lock (A): {status}";
    }

    /// <inheritdoc />
    public Scalar GetStatusColor()
    {
        return !Enabled ? new Scalar(160, 160, 160) : Detector.State == AwayState.Countdown ? Color : new Scalar(0, 255, 120);
    }
}
