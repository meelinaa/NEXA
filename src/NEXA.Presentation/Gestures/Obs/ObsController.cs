using System.Collections.Generic;
using NEXA.Application.Abstractions;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.Obs;
using NEXA.Presentation.Overlays;
using OpenCvSharp;

namespace NEXA.Presentation.Gestures.Obs;

/// <summary>
/// The OBS mode: one, two or three fingers shown briefly choose the first, second or third scene. It is off by default
/// and needs the WebSocket server of OBS in <c>appsettings.json</c>.
/// <para>
/// <b>Only scenes:</b> While the mode is on and a hand is visible, the other gestures wait, so that one finger does
/// not move the pointer and three fingers do not switch the desktop.
/// </para>
/// </summary>
/// <param name="switcher">Switches the scenes in OBS.</param>
/// <param name="detector">Counts the fingers.</param>
/// <param name="scenes">The names of the scenes for one, two and three fingers.</param>
public sealed class ObsController(ISceneSwitcher switcher, FingerCountDetector detector, IReadOnlyList<string> scenes)
    : ISwitchableGesture, IHudStatusProvider
{
    private static readonly Scalar Color = new(255, 140, 120);
    private bool _handVisible;

    /// <summary>
    /// Gets the detector.
    /// </summary>
    public FingerCountDetector Detector { get; } = detector;

    /// <summary>
    /// Gets the scene that was chosen last, or <c>null</c>.
    /// </summary>
    public string? LastScene { get; private set; }

    /// <inheritdoc />
    public string Name => "Obs";

    /// <inheritdoc />
    public char Key => '8';

    /// <inheritdoc />
    public string Description => "Toggle OBS Mode (One, Two or Three Fingers Choose a Scene)";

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
        if (Detector.Update(context.PrimaryHand) is { } count && count <= scenes.Count)
        {
            LastScene = scenes[count - 1];
            switcher.ShowScene(LastScene);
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

        string text = !switcher.IsConnected && LastScene != null ? "OBS: NOT CONNECTED"
            : LastScene != null ? $"OBS: {LastScene}"
            : "OBS MODE";
        OverlayText.Draw(context.Frame, text, new Point(20, context.FrameHeight - 200), 0.7, Color, 2);
    }

    /// <inheritdoc />
    public bool IsAvailable => switcher.IsSetUp;

    /// <inheritdoc />
    public string GetStatusText()
    {
        string status = !IsAvailable ? "not set up (see the README)"
            : !Enabled ? "OFF (press 8)"
            : !switcher.IsConnected ? "On, not connected"
            : $"On (1 to {scenes.Count} fingers)";
        return $"OBS (8): {status}";
    }

    /// <inheritdoc />
    public Scalar GetStatusColor()
    {
        return !Enabled ? new Scalar(160, 160, 160) : switcher.IsConnected ? Color : new Scalar(60, 60, 235);
    }
}
