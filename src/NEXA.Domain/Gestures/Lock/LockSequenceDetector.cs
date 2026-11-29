using System;
using System.Collections.Generic;
using NEXA.Domain.Tracking.Hand;
using OpenCvSharp;

namespace NEXA.Domain.Gestures.Lock;

/// <summary>
/// Domain-level analyzer evaluating the dual-hand 4-stage intentional security sequence (Open -> Fist -> Open -> Fist) to lock the Windows PC.
/// <para>
/// <b>What it is:</b> A multi-state temporal posture state machine requiring both hands to guard the OS lock workstation function against accidental triggers.
/// </para>
/// <para>
/// <b>What it does:</b>
/// <list type="number">
/// <item><description>Requires two tracked hands in the scene simultaneously.</description></item>
/// <item><description>Validates the sequence: BothOpen1 &rarr; BothFist1 &rarr; BothOpen2 &rarr; BothFist2.</description></item>
/// <item><description>Enforces a 800ms transition timeout between consecutive posture changes.</description></item>
/// <item><description>Debounces each stage for &ge; 2 consecutive frames to eliminate sensor flicker.</description></item>
/// <item><description>Dispatches a lock trigger only when all 4 milestones are successfully completed by both hands in order.</description></item>
/// </list>
/// </para>
/// </summary>
public class LockSequenceDetector
{
    private const int RequiredPoseFrames = 2;

    /// <summary>
    /// Initializes a new instance of the <see cref="LockSequenceDetector"/> class.
    /// </summary>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    public LockSequenceDetector(TimeProvider? time = null)
    {
        State = new LockSequenceState(time ?? TimeProvider.System);
    }

    /// <summary>
    /// Gets the internal state machine tracking sequence milestones and timers.
    /// </summary>
    public LockSequenceState State { get; }

    /// <summary>
    /// Gets or sets a value indicating whether PC lock sequence detection is active.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Evaluates the tracked hands for the current frame to advance or reset the lock sequence.
    /// </summary>
    /// <param name="hands">The list of active tracked hands (must contain at least 2 hands).</param>
    /// <returns><c>true</c> if all 4 steps were successfully completed by both hands and the PC should be locked; otherwise, <c>false</c>.</returns>
    public bool Update(List<TrackedHand>? hands)
    {
        bool isTooSlow = State.StepTimer.Elapsed.TotalSeconds > State.StepTimeoutSeconds;
        if (!Enabled || State.InCooldown || isTooSlow)
        {
            State.Reset();
            return false;
        }

        // Require at least 2 hands to prevent accidental single-hand triggers
        if (hands == null || hands.Count < 2)
        {
            State.ConsecutivePoseFrames = 0;
            return false;
        }

        TrackedHand hand1 = hands[0];
        TrackedHand hand2 = hands[1];

        // Midpoint between both hands for AR badge position
        float midX = (hand1.SmoothedLandmarks2D[9].X + hand2.SmoothedLandmarks2D[9].X) / 2f;
        float midY = (hand1.SmoothedLandmarks2D[9].Y + hand2.SmoothedLandmarks2D[9].Y) / 2f;
        State.LastHandPos = new Point2f(midX, midY);

        // The sequence alternates between open hands and fists
        bool needsOpenHands = State.CurrentStep is LockSequenceStep.Idle or LockSequenceStep.Fist1;
        bool hasRequiredPose = needsOpenHands
            ? IsOpenPalm(hand1) && IsOpenPalm(hand2)
            : IsFist(hand1) && IsFist(hand2);

        // Only consecutive frames count, so single misdetected frames cannot add up
        State.ConsecutivePoseFrames = hasRequiredPose ? State.ConsecutivePoseFrames + 1 : 0;
        if (State.ConsecutivePoseFrames < RequiredPoseFrames)
        {
            return false;
        }

        State.ConsecutivePoseFrames = 0;
        State.CurrentStep++;
        State.StepTimer.Restart();

        if (State.CurrentStep != LockSequenceStep.Fist2)
        {
            return false;
        }

        State.SinceLastLock.Restart();
        State.Reset();
        return true;
    }

    /// <summary>
    /// Evaluates whether the hand is in an Open Palm posture.
    /// </summary>
    private static bool IsOpenPalm(TrackedHand hand)
    {
        if (hand.Gesture == HandGesture.OpenPalm)
        {
            return true;
        }

        double distThumb0 = hand.Distance(4, 0);
        double distThumb2 = hand.Distance(2, 0);
        double distIndex0 = hand.Distance(8, 0);
        double distIndex5 = hand.Distance(5, 0);
        double distMiddle0 = hand.Distance(12, 0);
        double distMiddle9 = hand.Distance(9, 0);
        double distRing0 = hand.Distance(16, 0);
        double distRing13 = hand.Distance(13, 0);
        double distPinky0 = hand.Distance(20, 0);
        double distPinky17 = hand.Distance(17, 0);

        return distThumb0 > distThumb2 * 1.05 &&
               distIndex0 > distIndex5 * 1.10 &&
               distMiddle0 > distMiddle9 * 1.10 &&
               distRing0 > distRing13 * 1.10 &&
               distPinky0 > distPinky17 * 1.10;
    }

    /// <summary>
    /// Evaluates whether the hand is in a Fist posture.
    /// </summary>
    private static bool IsFist(TrackedHand hand)
    {
        if (hand.Gesture == HandGesture.Fist)
        {
            return true;
        }

        double distIndex0 = hand.Distance(8, 0);
        double distIndex5 = hand.Distance(5, 0);
        double distMiddle0 = hand.Distance(12, 0);
        double distMiddle9 = hand.Distance(9, 0);
        double distRing0 = hand.Distance(16, 0);
        double distRing13 = hand.Distance(13, 0);
        double distPinky0 = hand.Distance(20, 0);
        double distPinky17 = hand.Distance(17, 0);

        return distIndex0 < distIndex5 * 1.15 &&
               distMiddle0 < distMiddle9 * 1.15 &&
               distRing0 < distRing13 * 1.15 &&
               distPinky0 < distPinky17 * 1.15;
    }
}
