using System;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Hand;
using OpenCvSharp;

namespace NEXA.Domain.Gestures.CircleUndo;

/// <summary>
/// Domain-level analyzer evaluating the Peace-sign wrist-twist gesture to execute Undo and Redo actions.
/// <para>
/// <b>What it is:</b> An angular wrist orientation analyzer tracking rotational wrist tilts like turning a key.
/// </para>
/// <para>
/// <b>What it does:</b>
/// <list type="number">
/// <item><description>Detects strict Peace posture (Index and Middle extended in V-shape; other fingers curled).</description></item>
/// <item><description>Locks the initial orientation baseline upon gesture entry.</description></item>
/// <item><description>Evaluates intentional wrist tilt within a relaxed 3.0-second interactive window:</description></item>
/// <item><description>Tilt Left &le; -42&deg; (Counter-Clockwise) &rarr; <see cref="CircleUndoAction.Undo"/> (Ctrl + Z).</description></item>
/// <item><description>Tilt Right &ge; +42&deg; (Clockwise) &rarr; <see cref="CircleUndoAction.Redo"/> (Ctrl + Y).</description></item>
/// </list>
/// </para>
/// </summary>
public class CircleUndoDetector
{
    private readonly PoseTolerance _pose;

    /// <summary>
    /// Gets the internal state machine tracking wrist angles and cooldowns.
    /// </summary>
    public CircleUndoState State { get; }

    /// <summary>
    /// Gets or sets a value indicating whether wrist-twist Undo/Redo detection is enabled.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Required angular tilt in degrees (42°) to trigger an Undo or Redo action.
    /// </summary>
    public double TriggerAngleThresholdDeg { get; set; } = 42.0;

    /// <summary>
    /// Initializes a new instance of the <see cref="CircleUndoDetector"/> class.
    /// </summary>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    public CircleUndoDetector(TimeProvider? time = null)
    {
        time ??= TimeProvider.System;
        State = new CircleUndoState(time);
        _pose = new PoseTolerance(time);
    }

    /// <summary>
    /// Evaluates the primary tracked hand for the current frame to detect intentional wrist twists.
    /// </summary>
    /// <param name="hand">The tracked hand instance.</param>
    /// <returns>A <see cref="CircleUndoAction"/> if a twist threshold is reached; otherwise, <see cref="CircleUndoAction.None"/>.</returns>
    public CircleUndoAction Update(TrackedHand? hand)
    {
        if (!Enabled || hand == null || State.InCooldown)
        {
            if (!State.InCooldown)
            {
                State.Reset();
            }
            return CircleUndoAction.None;
        }

        // 1. Verify Peace Gesture Posture
        bool isPeace = hand.Gesture == HandGesture.Peace;
        if (!_pose.Update(isPeace))
        {
            State.Reset();
            return CircleUndoAction.None;
        }

        if (!isPeace)
        {
            return CircleUndoAction.None; // A short interruption
        }

        Point2f wrist = hand.SmoothedLandmarks2D[0];
        Point2f indexTip = hand.SmoothedLandmarks2D[8];
        Point2f middleTip = hand.SmoothedLandmarks2D[12];
        Point2f tipCenter = new((indexTip.X + middleTip.X) / 2f, (indexTip.Y + middleTip.Y) / 2f);

        State.WristPos = wrist;
        State.FingerTipsPos = tipCenter;
        State.IsTracking = true;

        // 2. Compute Orientation Vector from Wrist to Tips Center
        double dx = tipCenter.X - wrist.X;
        double dy = tipCenter.Y - wrist.Y;
        double angleRad = Math.Atan2(dy, dx);
        double angleDeg = angleRad * 180.0 / Math.PI;

        // 3. Establish Baseline on Gesture Entry or after 3.0s idle reset
        if (!State.InitialAngleDeg.HasValue || State.SessionTimer.Elapsed.TotalSeconds > 3.5)
        {
            State.InitialAngleDeg = angleDeg;
            State.SessionTimer.Restart();
            State.AngleDeltaDeg = 0.0;
            return CircleUndoAction.None;
        }

        // 4. Calculate Signed Angle Delta relative to Initial Baseline
        double delta = angleDeg - State.InitialAngleDeg.Value;
        while (delta > 180.0) delta -= 360.0;
        while (delta < -180.0) delta += 360.0;

        State.AngleDeltaDeg = delta;

        // 5. Check Thresholds: Tilt Left (<= -42°) -> UNDO | Tilt Right (>= +42°) -> REDO
        if (delta <= -TriggerAngleThresholdDeg)
        {
            State.LastAction = "UNDO";
            State.LastActionCenter = tipCenter;
            State.SinceLastAction.Restart();
            State.Reset();
            return CircleUndoAction.Undo;
        }
        else if (delta >= TriggerAngleThresholdDeg)
        {
            State.LastAction = "REDO";
            State.LastActionCenter = tipCenter;
            State.SinceLastAction.Restart();
            State.Reset();
            return CircleUndoAction.Redo;
        }

        return CircleUndoAction.None;
    }
}
