using System;
using System.Collections.Generic;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Hand;
using OpenCvSharp;

namespace NEXA.Domain.Gestures.MonitorThrow;

/// <summary>
/// Domain-level analyzer detecting edge-on ("Knife Hand") horizontal swipe gestures to transfer windows across desktop monitors.
/// <para>
/// <b>What it is:</b> A spatial gesture analyzer combining hand surface normal estimation with horizontal velocity kinematics.
/// </para>
/// <para>
/// <b>What it does:</b>
/// <list type="number">
/// <item><description><b>Hand Orientation Estimation:</b> Computes the 2D projection ratio between Index MCP [5] and Pinky MCP [17] relative to Palm size [0-9]. When the hand is turned side-on toward the camera, this ratio drops below 0.45.</description></item>
/// <item><description><b>Swipe Kinematics:</b> Analyzes rapid horizontal displacement (&gt;55px in &lt;250ms) with minimal vertical variance (&lt;45px).</description></item>
/// <item><description><b>Cooldown Protection:</b> Enforces an 800ms refractory period following every transfer to prevent runaway display cycles.</description></item>
/// </list>
/// </para>
/// </summary>
public class MonitorThrowDetector
{
    private readonly GestureTimer _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="MonitorThrowDetector"/> class.
    /// </summary>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    public MonitorThrowDetector(TimeProvider? time = null)
    {
        time ??= TimeProvider.System;
        State = new MonitorThrowState(time);
        _clock = new GestureTimer(time);
        _clock.Restart();
    }

    /// <summary>
    /// Gets the internal state container tracking posture metrics and velocity queues.
    /// </summary>
    public MonitorThrowState State { get; }

    /// <summary>
    /// Gets or sets a value indicating whether monitor throw gesture detection is enabled.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Threshold ratio between knuckle distance (Index MCP to Pinky MCP) and palm size below which the hand is classified as edge-on.
    /// </summary>
    public const double EdgeOnThreshold = 0.45;

    /// <summary>
    /// Minimum horizontal pixel displacement required within the velocity window.
    /// </summary>
    public const double MinSwipeDistance = 55.0;

    /// <summary>
    /// Maximum allowed vertical drift during a valid horizontal throw swipe.
    /// </summary>
    public const double MaxVerticalDrift = 45.0;

    /// <summary>
    /// Evaluates tracked hand data for the current frame to detect multi-monitor throw gestures.
    /// </summary>
    /// <param name="hand">The tracked hand instance.</param>
    /// <param name="inputSink">The output adapter holding the focused target window.</param>
    /// <returns>A <see cref="MonitorThrowDecision"/> if a transfer was triggered; otherwise, <c>null</c>.</returns>
    public MonitorThrowDecision? Update(TrackedHand? hand, IInputSink inputSink)
    {
        IntPtr targetHwnd = inputSink.LastFocusedHwnd;
        if (!Enabled || hand == null || State.InCooldown || targetHwnd == IntPtr.Zero)
        {
            Suspend();
            return null;
        }

        double palmSize = hand.Distance(0, 9);
        double knuckleDist = hand.Distance(5, 17); // Distance between Index MCP and Pinky MCP
        double knuckleRatio = knuckleDist / Math.Max(1.0, palmSize);

        State.KnuckleCompressionRatio = knuckleRatio;

        // Verify edge-on posture: Knuckles compressed in 2D projection and hand is not a fist
        bool isNotFist = hand.Gesture != "Fist" && hand.Gesture != "Pinch Closed";
        bool isEdgeOn = isNotFist && knuckleRatio <= EdgeOnThreshold;
        State.IsEdgeOnPosture = isEdgeOn;

        if (!isEdgeOn)
        {
            State.History.Clear();
            return null;
        }

        Point2f palmCenter = hand.SmoothedLandmarks2D[9];
        TimeSpan now = _clock.Elapsed;

        State.History.Enqueue((palmCenter.X, palmCenter.Y, now));

        // Purge samples older than 250ms
        while (State.History.Count > 0 && (now - State.History.Peek().Time).TotalMilliseconds > 250.0)
        {
            State.History.Dequeue();
        }

        if (State.History.Count >= 3)
        {
            (double X, double Y, TimeSpan Time) oldest = State.History.Peek();
            double deltaX = palmCenter.X - oldest.X;
            double deltaY = Math.Abs(palmCenter.Y - oldest.Y);

            if (Math.Abs(deltaX) > MinSwipeDistance && deltaY < MaxVerticalDrift)
            {
                MonitorThrowDirection dir = deltaX > 0
                    ? MonitorThrowDirection.Right
                    : MonitorThrowDirection.Left;

                State.LastDirection = dir == MonitorThrowDirection.Right ? "RIGHT" : "LEFT";
                State.SinceLastThrow.Restart();
                State.LastSwipeCenter = palmCenter;
                State.History.Clear();

                return new MonitorThrowDecision(dir, targetHwnd);
            }
        }

        return null;
    }

    /// <summary>
    /// Discards the current movement. The cooldown keeps running.
    /// </summary>
    public void Suspend()
    {
        State.History.Clear();
        State.IsEdgeOnPosture = false;
    }
}
