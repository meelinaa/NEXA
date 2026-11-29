using NEXA.Application.Abstractions;
using NEXA.Application.Common;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.MonitorThrow;
using NEXA.Domain.Tracking.Hand;
using NEXA.Presentation.Overlays;
using OpenCvSharp;

namespace NEXA.Presentation.Gestures.MonitorThrow;

/// <summary>
/// Application adapter orchestrating multi-monitor window transfers and augmented reality holographic feedback rendering.
/// <para>
/// <b>What it is:</b> The controller managing cross-display window translocation.
/// </para>
/// </summary>
public class MonitorThrowController : IHudStatusProvider, IGestureController
{
    private readonly IInputSink _inputSink;
    private readonly MonitorThrowRenderer _renderer;

    /// <summary>
    /// The core domain detector evaluating edge-on hand posture and swipe kinematics.
    /// </summary>
    public MonitorThrowDetector Detector { get; }

    /// <summary>
    /// Gets or sets a value indicating whether monitor throw gestures are active.
    /// </summary>
    public bool Enabled
    {
        get => Detector.Enabled;
        set => Detector.Enabled = value;
    }

    /// <inheritdoc/>
    public string Name => "MonitorThrow";

    /// <inheritdoc/>
    public GesturePriority Priority => GesturePriority.OneHand;

    /// <inheritdoc/>
    public bool IsEngaged => State.IsEdgeOnPosture || State.InCooldown;

    /// <summary>
    /// Gets the internal state machine from the detector.
    /// </summary>
    public MonitorThrowState State => Detector.State;

    /// <summary>
    /// Initializes a new instance of the <see cref="MonitorThrowController"/> class.
    /// </summary>
    /// <param name="inputSink">The output adapter for OS display topology and window inputs.</param>
    /// <param name="detector">Optional custom monitor throw detector.</param>
    /// <param name="renderer">Optional custom renderer.</param>
    public MonitorThrowController(
        IInputSink inputSink,
        MonitorThrowDetector? detector = null,
        MonitorThrowRenderer? renderer = null)
    {
        _inputSink = inputSink;
        Detector = detector ?? new MonitorThrowDetector();
        _renderer = renderer ?? new MonitorThrowRenderer();
    }

    /// <summary>
    /// Evaluates the tracked hand for the current frame and transfers the focused window across monitors if triggered.
    /// </summary>
    /// <param name="hand">The tracked hand instance.</param>
    public void Update(TrackedHand? hand)
    {
        MonitorThrowDecision? decision = Detector.Update(hand, _inputSink);
        if (decision != null)
        {
            _inputSink.MoveWindowToAdjacentMonitor(decision.Window, decision.Direction == MonitorThrowDirection.Right);
        }
    }

    /// <inheritdoc/>
    public void Process(FrameContext context)
    {
        Update(context.PrimaryHand);
    }

    /// <inheritdoc/>
    public void Suspend()
    {
        Detector.Suspend();
    }

    /// <summary>
    /// Renders edge-on posture indicators and holographic monitor transfer arrows onto the camera frame.
    /// </summary>
    /// <param name="frame">The camera image frame to draw on.</param>
    /// <param name="hand">The active tracked hand.</param>
    public void RenderFeedback(Mat frame, TrackedHand? hand)
    {
        _renderer.Render(frame, hand, State);
    }

    /// <inheritdoc/>
    public void Render(FrameContext context)
    {
        RenderFeedback(context.Frame, context.PrimaryHand);
    }

    /// <inheritdoc/>
    public string GetStatusText()
    {
        string throwStatus = Enabled
            ? (State.InCooldown ? "Cooldown (800ms)" : (State.IsEdgeOnPosture ? "Edge of the hand detected!" : "Ready (swipe with the edge of the hand)"))
            : "OFF (press M)";
        return TextSanitizer.ToSafeAscii($"Monitor (M): {throwStatus}");
    }

    /// <inheritdoc/>
    public Scalar GetStatusColor()
    {
        if (!Enabled) return new Scalar(160, 160, 160);
        return State.IsEdgeOnPosture ? new Scalar(255, 100, 200) : new Scalar(0, 255, 120);
    }
}

