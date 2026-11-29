using System;
using NEXA.Application.Abstractions;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.Scroll;
using NEXA.Domain.Tracking.Hand;
using NEXA.Presentation.Overlays;
using OpenCvSharp;

namespace NEXA.Presentation.Gestures.Scroll;

/// <summary>
/// Application adapter bridging domain swipe detection with OS scroll input injection and OpenCV visual feedback rendering.
/// <para>
/// <b>What it is:</b> The orchestration controller for swipe-to-scroll functionality.
/// </para>
/// </summary>
public class ScrollController : IHudStatusProvider, IGestureController
{
    private readonly IInputSink _inputSink;
    private readonly ScrollFeedbackRenderer _renderer;

    /// <summary>
    /// The core domain detector handling swipe analysis and momentum physics.
    /// </summary>
    public ScrollDetector Detector { get; }

    /// <summary>
    /// Gets or sets a value indicating whether scroll processing is enabled.
    /// </summary>
    public bool Enabled
    {
        get => Detector.Enabled;
        set => Detector.Enabled = value;
    }

    /// <inheritdoc/>
    public string Name => "Scroll";

    /// <inheritdoc/>
    public GesturePriority Priority => GesturePriority.OneHand;

    /// <inheritdoc/>
    public bool IsEngaged => State.IsSwiping;

    /// <summary>
    /// Gets the internal swipe state machine from the detector.
    /// </summary>
    public SwipeState State => Detector.State;

    /// <summary>
    /// Gets a value indicating whether the 3-second activation window is currently open.
    /// </summary>
    public bool IsWindowActive => Detector.IsWindowActive;

    /// <summary>
    /// Gets the remaining active duration in seconds before the scroll window closes.
    /// </summary>
    public double RemainingWindowSeconds => Detector.RemainingWindowSeconds;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScrollController"/> class.
    /// </summary>
    /// <param name="inputSink">The output adapter to receive wheel deltas.</param>
    /// <param name="detector">Optional custom scroll detector.</param>
    /// <param name="renderer">Optional custom feedback renderer.</param>
    public ScrollController(
        IInputSink inputSink,
        ScrollDetector? detector = null,
        ScrollFeedbackRenderer? renderer = null)
    {
        _inputSink = inputSink;
        Detector = detector ?? new ScrollDetector();
        _renderer = renderer ?? new ScrollFeedbackRenderer();
    }

    /// <summary>
    /// Processes ongoing momentum inertia coasting each frame and dispatches resulting wheel movements to the OS.
    /// </summary>
    public void UpdateMomentum()
    {
        ScrollDecision? decision = Detector.UpdateMomentum();
        if (decision != null)
        {
            _inputSink.Scroll(decision.WheelDelta);
        }
    }

    /// <summary>
    /// Evaluates hand movements in the current frame and dispatches immediate scroll actions to the OS.
    /// </summary>
    /// <param name="hand">The tracked hand instance.</param>
    public void Update(TrackedHand? hand)
    {
        ScrollDecision? decision = Detector.Update(hand);
        if (decision != null)
        {
            _inputSink.Scroll(decision.WheelDelta);
        }
    }

    /// <inheritdoc/>
    public void Process(FrameContext context)
    {
        UpdateMomentum();
        Update(context.PrimaryHand);
    }

    /// <inheritdoc/>
    public void Suspend()
    {
        Detector.Suspend();
    }

    /// <summary>
    /// Renders floating animated swipe arrows and real-time regression slope text onto the camera frame.
    /// </summary>
    /// <param name="frame">The camera image frame to draw on.</param>
    public void RenderFeedback(Mat frame)
    {
        _renderer.Render(frame, Detector);
    }

    /// <inheritdoc/>
    public void Render(FrameContext context)
    {
        RenderFeedback(context.Frame);
    }

    /// <inheritdoc/>
    public string GetStatusText()
    {
        string scrollStatus;
        if (!Enabled)
            scrollStatus = "OFF (press W)";
        else if (!IsWindowActive)
            scrollStatus = "Locked (point first)";
        else if (State.WaitingForRest)
            scrollStatus = $"Cooldown ({RemainingWindowSeconds:F1}s)";
        else
            scrollStatus = $"Ready ({RemainingWindowSeconds:F1}s)";

        return $"Scroll (W): {scrollStatus}";
    }

    /// <inheritdoc/>
    public Scalar GetStatusColor()
    {
        if (!Enabled) return new Scalar(160, 160, 160);
        if (!IsWindowActive) return new Scalar(120, 120, 120);
        if (State.WaitingForRest) return new Scalar(0, 180, 255);
        return new Scalar(0, 255, 120);
    }
}
