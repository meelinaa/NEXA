using System;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Face;
using NEXA.Domain.Tracking.Hand;
using OpenCvSharp;

namespace NEXA.Domain.Gestures.ShhhMute;

/// <summary>
/// Domain-level analyzer evaluating the 4-finger upright posture (4 fingers extended in front of the mouth) to toggle master microphone input mute.
/// <para>
/// <b>What it is:</b> A multi-modal spatial analyzer correlating facial landmark mouth targets with the 4-finger hand posture.
/// </para>
/// <para>
/// <b>What it does:</b>
/// <list type="number">
/// <item><description>Detects upright vertical 4-finger posture (Index, Middle, Ring, Pinky extended, Thumb tucked).</description></item>
/// <item><description>Computes Euclidean distance between the 4 fingertips and tracked mouth center.</description></item>
/// <item><description>Requires continuous hold inside the mouth target radius for &ge; 2.0s.</description></item>
/// <item><description>Enforces a 5.0s refractory cooldown after triggering to eliminate toggle flicker.</description></item>
/// </list>
/// </para>
/// </summary>
public class ShhhMuteDetector
{
    private readonly PoseTolerance _pose;

    /// <summary>
    /// Gets the internal state machine tracking hold timers, proximity, and cooldowns.
    /// </summary>
    public ShhhMuteState State { get; }

    /// <summary>
    /// Gets or sets a value indicating whether "Shhh" gesture detection is enabled.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Initializes a new instance of the <see cref="ShhhMuteDetector"/> class.
    /// </summary>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    public ShhhMuteDetector(TimeProvider? time = null)
    {
        time ??= TimeProvider.System;
        State = new ShhhMuteState(time);
        _pose = new PoseTolerance(time);
    }

    /// <summary>
    /// Evaluates the primary hand relative to the detected face for the current frame.
    /// </summary>
    /// <param name="hand">The primary tracked hand instance.</param>
    /// <param name="face">The primary tracked face instance.</param>
    /// <returns><c>true</c> if 4 fingers were held in front of the mouth for 2.0s and mute should be toggled; otherwise, <c>false</c>.</returns>
    public bool Update(TrackedHand? hand, TrackedFace? face)
    {
        if (!Enabled || hand == null || face == null || State.InCooldown)
        {
            if (!State.InCooldown)
            {
                State.Reset();
            }
            return false;
        }

        State.LastMouthCenter = face.MouthCenter;

        // The fingers must stay in front of the mouth for the required time without a longer interruption
        bool isAtMouth = IsFourFingerPosture(hand) && IsNearMouth(hand, face);
        if (!_pose.Update(isAtMouth))
        {
            State.Reset();
            return false;
        }

        if (!isAtMouth)
        {
            return false;
        }

        State.IsInProximity = true;
        if (!State.HoldTimer.IsRunning)
        {
            State.HoldTimer.Restart();
        }

        if (State.HoldTimer.Elapsed.TotalSeconds < State.RequiredHoldSeconds)
        {
            return false;
        }

        State.SinceLastToggle.Restart();
        State.Reset();
        _pose.Reset();
        return true;
    }

    private static bool IsNearMouth(TrackedHand hand, TrackedFace face)
    {
        Point2f index = hand.SmoothedLandmarks2D[8];
        Point2f middle = hand.SmoothedLandmarks2D[12];
        Point2f ring = hand.SmoothedLandmarks2D[16];
        Point2f pinky = hand.SmoothedLandmarks2D[20];
        Point2f center = new((index.X + middle.X + ring.X + pinky.X) / 4f, (index.Y + middle.Y + ring.Y + pinky.Y) / 4f);

        double distance = Math.Min(
            center.DistanceTo(face.MouthCenter),
            Math.Min(index.DistanceTo(face.MouthCenter), middle.DistanceTo(face.MouthCenter)));

        return distance <= face.MouthRadius * 1.55; // A comfortable margin around the mouth
    }

    /// <summary>
    /// Helper evaluating whether the hand is in an upright 4-finger posture (4 fingers extended, thumb tucked).
    /// </summary>
    public static bool IsFourFingerPosture(TrackedHand hand)
    {
        HandShape shape = HandShape.Of(hand);

        // The middle fingertip is above the wrist
        bool isUpright = hand.SmoothedLandmarks2D[12].Y < hand.SmoothedLandmarks2D[0].Y;

        return shape is { IsOpen: true, Thumb: FingerState.Folded } && isUpright;
    }
}
