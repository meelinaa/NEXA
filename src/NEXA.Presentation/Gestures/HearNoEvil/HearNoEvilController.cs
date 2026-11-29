using System;
using System.Collections.Generic;
using NEXA.Application.Common;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.HearNoEvil;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Face;
using NEXA.Domain.Tracking.Hand;
using OpenCvSharp;

namespace NEXA.Presentation.Gestures.HearNoEvil;

/// <summary>
/// Controller coordinating the "Hear No Evil" hands-to-ears speaker audio mute gesture with OS audio sinks and AR visual feedback.
/// <para>
/// <b>What it is:</b> Application service linking spatial face/hand ear-proximity detection to Windows master speaker sound muting.
/// </para>
/// </summary>
public class HearNoEvilController : IHudStatusProvider, IGestureController
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(1);

    private readonly GestureTimer _sinceRefresh;
    private readonly IAudioSink _audioSink;
    private readonly HearNoEvilRenderer _renderer;

    /// <summary>
    /// Gets the domain detector evaluating hands at the ears.
    /// </summary>
    public HearNoEvilDetector Detector { get; }

    /// <summary>
    /// Gets the underlying state machine.
    /// </summary>
    public HearNoEvilState State => Detector.State;

    /// <summary>
    /// Gets or sets a value indicating whether the Hear No Evil gesture is enabled.
    /// </summary>
    public bool Enabled
    {
        get => Detector.Enabled;
        set => Detector.Enabled = value;
    }

    /// <inheritdoc/>
    public string Name => "HearNoEvil";

    /// <inheritdoc/>
    public GesturePriority Priority => GesturePriority.TwoHands;

    /// <inheritdoc/>
    public bool IsEngaged => State.IsInProximity;

    /// <summary>
    /// Initializes a new instance of the <see cref="HearNoEvilController"/> class.
    /// </summary>
    /// <param name="audioSink">The audio hardware output port.</param>
    /// <param name="detector">Optional custom detector instance.</param>
    /// <param name="renderer">Optional custom renderer instance.</param>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    public HearNoEvilController(
        IAudioSink audioSink,
        HearNoEvilDetector? detector = null,
        HearNoEvilRenderer? renderer = null,
        TimeProvider? time = null)
    {
        _audioSink = audioSink;
        Detector = detector ?? new HearNoEvilDetector(time);
        _renderer = renderer ?? new HearNoEvilRenderer();
        _sinceRefresh = new GestureTimer(time ?? TimeProvider.System);
        RefreshMuteState();
    }

    /// <summary>
    /// Evaluates the tracked hands and face for the current frame and executes master audio speaker mute/unmute when triggered.
    /// </summary>
    /// <param name="hands">The active tracked hands.</param>
    /// <param name="face">The detected face.</param>
    public void Update(List<TrackedHand> hands, TrackedFace? face)
    {
        if (Detector.Update(hands, face))
        {
            // Toggle Windows Master Speaker Volume Mute
            _audioSink.ToggleMute();
            State.IsSpeakerMuted = _audioSink.IsMuted();
        }
    }

    /// <inheritdoc/>
    public void Process(FrameContext context)
    {
        Update(context.TrackedHands, context.PrimaryFace);
        RefreshMuteState();
    }

    /// <inheritdoc/>
    public void Suspend()
    {
        State.Reset();
        RefreshMuteState();
    }

    /// <summary>
    /// Renders AR feedback including dynamic ear charging progress rings and sound mute state change banners.
    /// </summary>
    /// <param name="frame">The camera image frame to draw on.</param>
    /// <param name="face">The detected face instance.</param>
    /// <param name="hands">The active tracked hands.</param>
    public void RenderFeedback(Mat frame, TrackedFace? face, List<TrackedHand> hands)
    {
        _renderer.Render(frame, face, hands, State, Enabled);
    }

    /// <inheritdoc/>
    public void Render(FrameContext context)
    {
        RenderFeedback(context.Frame, context.PrimaryFace, context.TrackedHands);
    }

    /// <inheritdoc/>
    public string GetStatusText()
    {
        string soundStatus;
        if (!Enabled)
            soundStatus = "AUS (Taste E)";
        else if (State.IsInProximity)
            soundStatus = $"Muten: {(int)(State.HoldProgress * 100)}%";
        else
            soundStatus = State.IsSpeakerMuted ? "STUMM (Haende an Ohren)" : "Aktiv (Haende an Ohren)";

        return TextSanitizer.ToSafeAscii($"Sound (E): {soundStatus}");
    }

    /// <inheritdoc/>
    public Scalar GetStatusColor()
    {
        if (!Enabled) return new Scalar(160, 160, 160);
        if (State.IsInProximity) return new Scalar(0, 140, 255);
        if (State.IsSpeakerMuted) return new Scalar(0, 0, 255);
        return new Scalar(0, 255, 120);
    }

    // The sound can also be changed outside of NEXA, so the state is read again from time to time.
    private void RefreshMuteState()
    {
        if (_sinceRefresh.IsWithin(RefreshInterval))
        {
            return;
        }

        State.IsSpeakerMuted = _audioSink.IsMuted();
        _sinceRefresh.Restart();
    }
}
