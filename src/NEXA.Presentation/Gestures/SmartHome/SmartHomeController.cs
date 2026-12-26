using NEXA.Application.Abstractions;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.SmartHome;
using NEXA.Presentation.Overlays;
using OpenCvSharp;

namespace NEXA.Presentation.Gestures.SmartHome;

/// <summary>
/// The smart home mode: an open hand switches the lamp on, a fist switches it off, and a turned L dims it. It is off
/// by default and needs an MQTT server in <c>appsettings.json</c>.
/// <para>
/// <b>Only the lamp:</b> While the mode is on and a hand is visible, the other gestures wait, so that the open hand
/// does not scroll and the fist grabs no window.
/// </para>
/// </summary>
/// <param name="sink">Sends the commands to the lamp.</param>
/// <param name="detector">Recognizes the gestures.</param>
public sealed class SmartHomeController(ISmartHomeSink sink, LightGestureDetector detector) : ISwitchableGesture, IHudStatusProvider
{
    private static readonly Scalar Color = new(120, 220, 255);
    private bool _handVisible;

    /// <summary>
    /// Gets the detector.
    /// </summary>
    public LightGestureDetector Detector { get; } = detector;

    /// <summary>
    /// Gets the last command, for the feedback.
    /// </summary>
    public LightCommand? LastCommand { get; private set; }

    /// <inheritdoc />
    public string Name => "SmartHome";

    /// <inheritdoc />
    public char Key => '7';

    /// <inheritdoc />
    public string Description => "Toggle Smart Home Mode (Open Hand On, Fist Off, Turned L Dims)";

    /// <inheritdoc />
    public GesturePriority Priority => GesturePriority.Exclusive;

    /// <inheritdoc />
    public bool Enabled
    {
        get => Detector.Enabled;
        set => Detector.Enabled = value;
    }

    /// <inheritdoc />
    public bool IsEngaged => Enabled && _handVisible;

    /// <inheritdoc />
    public void Process(FrameContext context)
    {
        _handVisible = context.PrimaryHand != null;
        if (Detector.Update(context.PrimaryHand) is not { } command)
        {
            return;
        }

        LastCommand = command;
        switch (command.Kind)
        {
            case LightCommandKind.On:
                sink.SetLight(true);
                break;
            case LightCommandKind.Off:
                sink.SetLight(false);
                break;
            case LightCommandKind.Dim:
                sink.SetBrightness(command.Brightness);
                break;
        }
    }

    /// <inheritdoc />
    public void Suspend()
    {
        _handVisible = false;
        Detector.Reset();
    }

    /// <inheritdoc />
    public void Render(FrameContext context)
    {
        if (!Enabled)
        {
            return;
        }

        string text = LastCommand switch
        {
            { Kind: LightCommandKind.On } => "LAMP ON",
            { Kind: LightCommandKind.Off } => "LAMP OFF",
            { Kind: LightCommandKind.Dim } dim => $"LAMP {dim.Brightness}%",
            _ => "SMART HOME"
        };
        OverlayText.Draw(context.Frame, text, new Point(20, context.FrameHeight - 170), 0.7, Color, 2);

        if (context.PrimaryHand is { } hand && Detector.Progress > 0f)
        {
            Cv2.Ellipse(context.Frame, hand.PalmCenter.ToPixel(), new Size(45, 45), -90, 0, 360 * Detector.Progress, Color, 4, LineTypes.AntiAlias);
        }
    }

    /// <inheritdoc />
    public bool IsAvailable => sink.IsSetUp;

    /// <inheritdoc />
    public string GetStatusText()
    {
        string status = !IsAvailable ? "not set up (see the README)"
            : !Enabled ? "OFF (press 7)"
            : !sink.IsConnected ? "On, not connected yet"
            : "On (open hand, fist, turned L)";
        return $"Smart home (7): {status}";
    }

    /// <inheritdoc />
    public Scalar GetStatusColor()
    {
        return !Enabled ? new Scalar(160, 160, 160) : Color;
    }
}
