using NEXA.Application.Abstractions;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.Brightness;
using NEXA.Domain.Gestures.Volume;
using NEXA.Presentation.Overlays;
using OpenCvSharp;

namespace NEXA.Presentation.Gestures.Brightness;

/// <summary>
/// Changes the brightness of the screens when the left hand turns an L. The right hand keeps changing the volume.
/// </summary>
public sealed class BrightnessController : ISwitchableGesture, IHudStatusProvider
{
    private static readonly Scalar Color = new(120, 230, 255);

    private readonly IBrightnessSink _brightness;
    private readonly VolumeDetector _volume;

    /// <summary>
    /// Initializes a new instance of the <see cref="BrightnessController"/> class.
    /// </summary>
    /// <param name="brightness">Sets the brightness of the screens without waiting for them.</param>
    /// <param name="detector">Recognizes the turning L of the left hand.</param>
    /// <param name="volume">The volume gesture, which leaves the left hand to the brightness.</param>
    public BrightnessController(IBrightnessSink brightness, BrightnessDetector detector, VolumeDetector volume)
    {
        _brightness = brightness;
        Detector = detector;
        _volume = volume;
        _volume.IgnoreLeftHand = detector.Enabled;
    }

    /// <summary>
    /// Gets the detector.
    /// </summary>
    public BrightnessDetector Detector { get; }

    /// <inheritdoc />
    public string Name => "Brightness";

    /// <inheritdoc />
    public char Key => '1';

    /// <inheritdoc />
    public string Description => "Toggle Brightness (L with the Left Hand, Rotary Dial)";

    /// <inheritdoc />
    public GesturePriority Priority => GesturePriority.OneHand;

    /// <inheritdoc />
    public bool Enabled
    {
        get => Detector.Enabled;
        set
        {
            Detector.Enabled = value;

            // Without the brightness, the left hand changes the volume as before
            _volume.IgnoreLeftHand = value;
        }
    }

    /// <inheritdoc />
    public bool IsEngaged => Detector.IsActive;

    /// <inheritdoc />
    public void Process(FrameContext context)
    {
        if (Detector.Update(context.PrimaryHand, _brightness.Brightness) is { } percent)
        {
            _brightness.SetBrightness(percent);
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
        if (!Detector.IsActive)
        {
            return;
        }

        Point center = Detector.DialCenter.ToPixel();
        Cv2.Circle(context.Frame, center, 60, new Scalar(60, 60, 60), 6, LineTypes.AntiAlias);
        Cv2.Ellipse(context.Frame, center, new Size(60, 60), 135, 0, 270 * Detector.Brightness / 100.0, Color, 6, LineTypes.AntiAlias);
        string text = $"BRIGHTNESS {Detector.Brightness}%";
        Size size = OverlayText.GetSize(text, 0.6, 2);
        OverlayText.Draw(context.Frame, text, new Point(center.X - size.Width / 2, center.Y + 90), 0.6, Color, 2);
    }

    /// <inheritdoc />
    public string GetStatusText()
    {
        string status = !Enabled ? "OFF (press 1)"
            : Detector.IsActive ? $"{Detector.Brightness} %"
            : "Ready (L with the left hand)";
        return $"Brightness (1): {status}";
    }

    /// <inheritdoc />
    public Scalar GetStatusColor()
    {
        return !Enabled ? new Scalar(160, 160, 160) : Detector.IsActive ? Color : new Scalar(0, 255, 120);
    }
}
