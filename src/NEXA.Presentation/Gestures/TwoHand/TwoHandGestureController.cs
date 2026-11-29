using System;
using System.Collections.Generic;
using NEXA.Application.Common;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.TwoHand;
using NEXA.Domain.Tracking.Hand;
using NEXA.Infrastructure.Adapters.Output;
using OpenCvSharp;

namespace NEXA.Presentation.Gestures.TwoHand;

/// <summary>
/// Application controller orchestrating two-hand Maximize/Minimize window operations, Camera-Frame Screenshot capture, and Clap/Prayer Media Play/Pause.
/// <para>
/// <b>What it is:</b> The high-level application coordinator managing detection, command execution, and visual rendering for multi-hand interactions.
/// </para>
/// </summary>
public class TwoHandGestureController : IHudStatusProvider, IFrameProcessor
{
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

    /// <summary>
    /// Gets the internal state machine from the detector.
    /// </summary>
    public TwoHandGestureState State => Detector.State;

    /// <summary>
    /// Gets or sets the target output directory for saving screenshot PNG files.
    /// </summary>
    public string OutputDirectory
    {
        get => _actionExecutor.OutputDirectory;
        set => _actionExecutor.OutputDirectory = value;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TwoHandGestureController"/> class.
    /// </summary>
    /// <param name="inputSink">The output adapter for OS inputs.</param>
    /// <param name="screenshotSink">The output adapter for desktop screen capture.</param>
    /// <param name="detector">Optional custom detector instance.</param>
    /// <param name="actionExecutor">Optional custom action executor.</param>
    /// <param name="renderer">Optional custom renderer instance.</param>
    public TwoHandGestureController(
        IInputSink? inputSink = null,
        IScreenshotSink? screenshotSink = null,
        TwoHandGestureDetector? detector = null,
        TwoHandActionExecutor? actionExecutor = null,
        TwoHandGestureRenderer? renderer = null)
    {
        _inputSink = inputSink ?? new Win32InputSink();
        _actionExecutor = actionExecutor ?? new TwoHandActionExecutor(_inputSink, screenshotSink);
        Detector = detector ?? new TwoHandGestureDetector();
        _renderer = renderer ?? new TwoHandGestureRenderer();
    }

    /// <summary>
    /// Evaluates tracked hands for the current frame and executes window commands, screenshots, or media play/pause.
    /// </summary>
    /// <param name="hands">The list of active tracked hands.</param>
    /// <param name="frameWidth">Camera frame width in pixels.</param>
    /// <param name="frameHeight">Camera frame height in pixels.</param>
    public void Update(List<TrackedHand>? hands, int frameWidth = 1280, int frameHeight = 720)
    {
        TwoHandGestureDecision? decision = Detector.Update(hands, _inputSink);
        if (decision != null)
        {
            _actionExecutor.Execute(decision, State);
        }
    }

    public void Process(FrameContext context)
    {
        if (context.TrackedHands.Count == 2)
        {
            TrackedHand h1 = context.TrackedHands[0];
            TrackedHand h2 = context.TrackedHands[1];
            if (CameraFrameScreenshotDetector.IsLPosture(h1) && CameraFrameScreenshotDetector.IsLPosture(h2))
            {
                context.Arbitrator?.TryAcquire("TwoHand", highPriority: true);
            }
        }

        if (context.Arbitrator != null && !context.Arbitrator.CanExecute("TwoHand"))
        {
            return;
        }

        Update(context.TrackedHands, context.FrameWidth, context.FrameHeight);

        if (State.IsCameraFrameActive || State.ScreenshotHoldDurationSeconds > 0 || State.ConsecutiveClapFrames > 0)
        {
            context.Arbitrator?.TryAcquire("TwoHand", highPriority: true);
        }
        else
        {
            context.Arbitrator?.Release("TwoHand");
        }
    }

    /// <summary>
    /// Renders visual feedback (3.0s window countdown badge, camera viewfinder brackets, white flash, and action animations) onto the camera frame.
    /// </summary>
    /// <param name="frame">The camera image frame to draw on.</param>
    /// <param name="hands">The list of active tracked hands.</param>
    public void RenderFeedback(Mat frame, List<TrackedHand>? hands)
    {
        _renderer.Render(frame, State, _inputSink, hands);
    }

    /// <inheritdoc/>
    public void Render(FrameContext context)
    {
        RenderFeedback(context.Frame, context.TrackedHands);
    }

    /// <inheritdoc/>
    public string GetStatusText()
    {
        string twoHandStatus;
        if (!Enabled)
            twoHandStatus = "AUS (Taste T)";
        else if ((DateTime.Now - State.LastMediaPlayPauseTime).TotalMilliseconds < 1500)
            twoHandStatus = "> || PLAY / PAUSE gesendet!";
        else if (State.IsCameraFrameActive)
            twoHandStatus = "Kamera-Rahmen (2s Zusammenhalten)";
        else if ((DateTime.Now - State.LastScreenshotTime).TotalMilliseconds < 1500)
            twoHandStatus = GetScreenshotText(State.LastScreenshot);
        else if (State.InCooldown)
            twoHandStatus = $"Cooldown ({State.LastAction})";
        else if (State.IsWindowActive)
            twoHandStatus = $"Fenster ({State.RemainingWindowSeconds:F1}s)";
        else
            twoHandStatus = "Bereit (Klatsch >|| / Doppel-L / Faust)";

        return TextSanitizer.ToSafeAscii($"Zwei-Hand (T): {twoHandStatus}");
    }

    /// <inheritdoc/>
    public Scalar GetStatusColor()
    {
        if (!Enabled) return new Scalar(160, 160, 160);
        if ((DateTime.Now - State.LastMediaPlayPauseTime).TotalMilliseconds < 1500) return new Scalar(0, 220, 255);
        if (State.IsCameraFrameActive) return new Scalar(0, 255, 120);
        if ((DateTime.Now - State.LastScreenshotTime).TotalMilliseconds < 1500)
            return State.LastScreenshot.IsSaved ? new Scalar(255, 255, 255) : new Scalar(0, 0, 255);
        if (State.InCooldown) return new Scalar(0, 180, 255);
        if (State.IsWindowActive) return new Scalar(0, 255, 120);
        return new Scalar(120, 120, 120);
    }

    private static string GetScreenshotText(ScreenshotResult result) => result switch
    {
        { IsSaved: true, CopiedToClipboard: true } => "Screenshot gespeichert & kopiert!",
        { IsSaved: true } => "Screenshot gespeichert, aber nicht kopiert",
        { CopiedToClipboard: true } => "Screenshot nur kopiert, Speichern fehlgeschlagen",
        _ => "Screenshot fehlgeschlagen!"
    };
}
