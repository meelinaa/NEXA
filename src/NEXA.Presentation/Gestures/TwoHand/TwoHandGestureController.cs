using System;
using System.Collections.Generic;
using NEXA.Application.Abstractions;
using NEXA.Application.Common;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.TwoHand;
using NEXA.Domain.Tracking.Hand;
using NEXA.Presentation.Overlays;
using OpenCvSharp;

namespace NEXA.Presentation.Gestures.TwoHand;

/// <summary>
/// Application controller orchestrating two-hand Maximize/Minimize window operations, Camera-Frame Screenshot capture, and Clap/Prayer Media Play/Pause.
/// <para>
/// <b>What it is:</b> The high-level application coordinator managing detection, command execution, and visual rendering for multi-hand interactions.
/// </para>
/// </summary>
public class TwoHandGestureController : IHudStatusProvider, IGestureController
{
    private static readonly TimeSpan MessageDuration = TimeSpan.FromMilliseconds(1500);

    private readonly IInputSink _inputSink;
    private readonly TwoHandActionExecutor _actionExecutor;
    private readonly TwoHandGestureRenderer _renderer;

    /// <summary>
    /// The core domain detector evaluating Maximize, Minimize, Screenshot, and Play/Pause gestures.
    /// </summary>
    public TwoHandGestureDetector Detector { get; }

    /// <summary>
    /// Gets or sets a value indicating whether two-hand gesture processing is active.
    /// </summary>
    public bool Enabled
    {
        get => Detector.Enabled;
        set => Detector.Enabled = value;
    }

    /// <inheritdoc/>
    public string Name => "TwoHand";

    /// <inheritdoc/>
    public GesturePriority Priority => GesturePriority.TwoHands;

    /// <inheritdoc/>
    public bool IsEngaged =>
        State.IsCameraFrameActive ||
        State.ConsecutiveClapFrames > 0 ||
        State.ConsecutiveTouchFrames > 0 ||
        State.IsTouchActive;

    /// <summary>
    /// Gets the internal state machine from the detector.
    /// </summary>
    public TwoHandGestureState State => Detector.State;

    /// <summary>
    /// Initializes a new instance of the <see cref="TwoHandGestureController"/> class.
    /// </summary>
    /// <param name="inputSink">The output adapter for OS inputs.</param>
    /// <param name="screenshotSink">The output adapter for desktop screen capture.</param>
    /// <param name="detector">Optional custom detector instance.</param>
    /// <param name="actionExecutor">Optional custom action executor.</param>
    /// <param name="renderer">Optional custom renderer instance.</param>
    public TwoHandGestureController(
        IInputSink inputSink,
        IScreenshotSink screenshotSink,
        TwoHandGestureDetector? detector = null,
        TwoHandActionExecutor? actionExecutor = null,
        TwoHandGestureRenderer? renderer = null)
    {
        _inputSink = inputSink;
        _actionExecutor = actionExecutor ?? new TwoHandActionExecutor(_inputSink, screenshotSink);
        Detector = detector ?? new TwoHandGestureDetector();
        _renderer = renderer ?? new TwoHandGestureRenderer();
    }

    /// <summary>
    /// Evaluates tracked hands for the current frame and executes window commands, screenshots, or media play/pause.
    /// </summary>
    /// <param name="hands">The list of active tracked hands.</param>
    public void Update(List<TrackedHand>? hands)
    {
        TwoHandGestureDecision? decision = Detector.Update(hands, _inputSink);
        if (decision != null)
        {
            _actionExecutor.Execute(decision, State);
        }
    }

    /// <inheritdoc/>
    public void Process(FrameContext context)
    {
        Update(context.TrackedHands);
    }

    /// <inheritdoc/>
    public void Suspend()
    {
        Detector.Suspend();
    }

    /// <summary>
    /// Renders visual feedback (3.0s window countdown badge, camera viewfinder brackets, white flash, and action animations) onto the camera frame.
    /// </summary>
    /// <param name="frame">The camera image frame to draw on.</param>
    public void RenderFeedback(Mat frame)
    {
        _renderer.Render(frame, State, _inputSink);
    }

    /// <inheritdoc/>
    public void Render(FrameContext context)
    {
        RenderFeedback(context.Frame);
    }

    /// <inheritdoc/>
    public string GetStatusText()
    {
        string twoHandStatus;
        if (!Enabled)
            twoHandStatus = "OFF (press T)";
        else if (State.SinceLastPlayPause.IsWithin(MessageDuration))
            twoHandStatus = "> || PLAY / PAUSE sent!";
        else if (State.SinceLastScreenshot.IsWithin(MessageDuration)) // Comes first, because both hands are usually still visible
            twoHandStatus = GetScreenshotText(State.LastScreenshot);
        else if (State.IsCameraFrameActive)
            twoHandStatus = "Camera frame (hold together for 2s)";
        else if (State.InCooldown)
            twoHandStatus = $"Cooldown ({State.LastAction})";
        else if (State.IsWindowActive)
            twoHandStatus = $"Window ({State.RemainingWindowSeconds:F1}s)";
        else
            twoHandStatus = "Ready (clap >|| / two Ls / release a window)";

        return TextSanitizer.ToSafeAscii($"Two hands (T): {twoHandStatus}");
    }

    /// <inheritdoc/>
    public Scalar GetStatusColor()
    {
        if (!Enabled) return new Scalar(160, 160, 160);
        if (State.SinceLastPlayPause.IsWithin(MessageDuration)) return new Scalar(0, 220, 255);
        if (State.SinceLastScreenshot.IsWithin(MessageDuration))
            return State.LastScreenshot.IsSaved ? new Scalar(255, 255, 255) : new Scalar(0, 0, 255);
        if (State.IsCameraFrameActive) return new Scalar(0, 255, 120);
        if (State.InCooldown) return new Scalar(0, 180, 255);
        if (State.IsWindowActive) return new Scalar(0, 255, 120);
        return new Scalar(120, 120, 120);
    }

    private static string GetScreenshotText(ScreenshotResult result) => result switch
    {
        { IsSaved: true, CopiedToClipboard: true } => "Screenshot saved and copied!",
        { IsSaved: true } => "Screenshot saved, but not copied",
        { CopiedToClipboard: true } => "Screenshot copied, but saving failed",
        _ => "Screenshot failed!"
    };
}
