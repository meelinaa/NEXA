using NEXA.Application.Abstractions;
using NEXA.Application.Common;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.Volume;
using NEXA.Domain.Tracking.Hand;
using NEXA.Presentation.Overlays;
using OpenCvSharp;

namespace NEXA.Presentation.Gestures.Volume;

/// <summary>
/// Application adapter orchestrating continuous system master volume adjustments and holographic AR rotary dial rendering.
/// <para>
/// <b>What it is:</b> The controller managing audio level manipulation via hand tilt.
/// </para>
/// </summary>
public class VolumeController : IHudStatusProvider, IGestureController
{
    private readonly IAudioSink _audioSink;
    private readonly VolumeFeedbackRenderer _renderer;

    /// <summary>
    /// The core domain detector evaluating L-gesture posture and angular tilt.
    /// </summary>
    public VolumeDetector Detector { get; }

    /// <summary>
    /// Gets or sets a value indicating whether volume control is enabled.
    /// </summary>
    public bool Enabled
    {
        get => Detector.Enabled;
        set => Detector.Enabled = value;
    }

    /// <inheritdoc/>
    public string Name => "Volume";

    /// <inheritdoc/>
    public GesturePriority Priority => GesturePriority.OneHand;

    /// <inheritdoc/>
    public bool IsEngaged => State.IsActive;

    /// <summary>
    /// Gets the internal volume state machine.
    /// </summary>
    public VolumeState State => Detector.State;

    /// <summary>
    /// Initializes a new instance of the <see cref="VolumeController"/> class.
    /// </summary>
    /// <param name="audioSink">The audio adapter for OS master volume.</param>
    /// <param name="detector">Optional custom volume detector.</param>
    /// <param name="renderer">Optional custom volume renderer.</param>
    public VolumeController(
        IAudioSink audioSink,
        VolumeDetector? detector = null,
        VolumeFeedbackRenderer? renderer = null)
    {
        _audioSink = audioSink;
        Detector = detector ?? new VolumeDetector();
        _renderer = renderer ?? new VolumeFeedbackRenderer();
    }

    /// <summary>
    /// Evaluates tracked hand orientation and applies continuous volume adjustments to the OS.
    /// </summary>
    /// <param name="hand">The tracked hand instance.</param>
    public void Update(TrackedHand? hand)
    {
        (bool isActive, float targetVolume) = Detector.Update(hand, _audioSink);
        if (isActive)
        {
            _audioSink.SetMasterVolume(targetVolume);
        }
    }

    /// <inheritdoc/>
    public void Process(FrameContext context)
    {
        // The volume can only be changed while exactly one hand is visible.
        Update(context.TrackedHands.Count == 1 ? context.PrimaryHand : null);
    }

    /// <inheritdoc/>
    public void Suspend()
    {
        Detector.Reset();
    }

    /// <summary>
    /// Renders augmented-reality rotary gauge visuals and live volume percentages onto the camera frame.
    /// </summary>
    /// <param name="frame">The camera image frame to draw on.</param>
    public void RenderFeedback(Mat frame)
    {
        _renderer.Render(frame, State);
    }

    /// <inheritdoc/>
    public void Render(FrameContext context)
    {
        RenderFeedback(context.Frame);
    }

    /// <inheritdoc/>
    public string GetStatusText()
    {
        string volStatus;
        if (!Enabled)
            volStatus = "OFF (press V)";
        else if (State.IsActive)
            volStatus = $"Active: {(int)(State.SmoothedVolume * 100)}% ({State.AngleDelta:+0;-0;0} deg)";
        else
            volStatus = "Ready (turn an L)";

        return TextSanitizer.ToSafeAscii($"Volume (V): {volStatus}");
    }

    /// <inheritdoc/>
    public Scalar GetStatusColor() =>
        Enabled ? new Scalar(0, 255, 120) : new Scalar(160, 160, 160);
}

