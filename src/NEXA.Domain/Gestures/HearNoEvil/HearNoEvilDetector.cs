using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using NEXA.Domain.Tracking.Face;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures.HearNoEvil;

/// <summary>
/// Domain-level analyzer evaluating the "Hear No Evil" two-hands-to-ears posture to toggle master speaker sound output mute.
/// <para>
/// <b>What it is:</b> A multi-modal spatial analyzer correlating facial ear landmarks with two simultaneous hand positions.
/// </para>
/// <para>
/// <b>What it does:</b>
/// <list type="number">
/// <item><description>Requires two distinct hands held beside both sides of the head at ear/temple height (palms facing forward).</description></item>
/// <item><description>Evaluates Euclidean proximity across fingertips, MCP knuckles, palm centers, and wrists for both ears simultaneously.</description></item>
/// <item><description>Needs a visible face. If the hands cover the face, the last ear positions are used for a short time.</description></item>
/// <item><description>Requires continuous dual-hand hold inside ear proximity for &ge; 2.0s.</description></item>
/// <item><description>Enforces a 5.0s refractory cooldown after triggering to eliminate toggle flicker.</description></item>
/// </list>
/// </para>
/// </summary>
public class HearNoEvilDetector
{
    /// <summary>
    /// The longest time without a visible face after which a new hold can still start.
    /// </summary>
    public static readonly TimeSpan MaxFaceAge = TimeSpan.FromSeconds(1);

    /// <summary>
    /// The longest interruption after which a hold continues.
    /// </summary>
    private static readonly TimeSpan MaxGap = TimeSpan.FromMilliseconds(350);

    /// <summary>
    /// If the index fingertips or the thumbs are closer than this, the hands are touching. In palm sizes.
    /// </summary>
    private const double MinFingertipDistance = 0.8;

    /// <summary>
    /// If the palms are closer than this, the hands are touching. In palm sizes.
    /// </summary>
    private const double MinPalmDistance = 1.2;

    private float _earRadius;

    /// <summary>
    /// Gets the internal state machine tracking hold timers, proximity, and cooldowns.
    /// </summary>
    public HearNoEvilState State { get; }

    /// <summary>
    /// Gets or sets a value indicating whether "Hear No Evil" gesture detection is enabled.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Initializes a new instance of the <see cref="HearNoEvilDetector"/> class.
    /// </summary>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    public HearNoEvilDetector(TimeProvider? time = null)
    {
        State = new HearNoEvilState(time ?? TimeProvider.System);
    }

    /// <summary>
    /// Evaluates tracked hands relative to the detected face for the current frame.
    /// </summary>
    /// <param name="hands">The list of active tracked hands (must contain at least 2 hands).</param>
    /// <param name="face">The primary tracked face instance.</param>
    /// <returns><c>true</c> if both hands were held at the ears for 2.0s and speaker sound mute should be toggled; otherwise, <c>false</c>.</returns>
    public bool Update(List<TrackedHand> hands, TrackedFace? face)
    {
        if (face != null)
        {
            State.LastLeftEar = face.LeftEar;
            State.LastRightEar = face.RightEar;
            _earRadius = face.EarRadius * 1.35f;
            State.SinceLastFace.Restart();
        }

        // The hands can cover the face, so a running hold keeps the last ear positions. Without known
        // ear positions, two hands anywhere in the image must not change the sound.
        bool isHolding = State.HoldTimer.IsRunning && State.SinceLastProximity.IsWithin(MaxGap);
        bool knowsEarPositions = isHolding || State.SinceLastFace.IsWithin(MaxFaceAge);

        // Require at least 2 hands present in the scene
        if (!Enabled || hands == null || hands.Count < 2 || State.InCooldown || !knowsEarPositions)
        {
            State.Reset();
            return false;
        }

        TrackedHand hand1 = hands[0];
        TrackedHand hand2 = hands[1];

        // Disambiguation: If fingers are touching (e.g. Screenshot framing box in front of face), Screenshot has strict priority over Mute!
        Vector2 index1 = hand1.SmoothedLandmarks2D[8];
        Vector2 index2 = hand2.SmoothedLandmarks2D[8];
        Vector2 thumb1 = hand1.SmoothedLandmarks2D[4];
        Vector2 thumb2 = hand2.SmoothedLandmarks2D[4];

        double distIndex = Vector2.Distance(index1, index2);
        double distThumb = Vector2.Distance(thumb1, thumb2);
        double palmDist = Vector2.Distance(hand1.PalmCenter, hand2.PalmCenter);

        double palmSize = (hand1.PalmSize + hand2.PalmSize) / 2.0;
        if (Math.Min(distIndex, distThumb) < palmSize * MinFingertipDistance || palmDist < palmSize * MinPalmDistance)
        {
            // Hands are touching or close together in the center -> Screenshot / Clap / Framing, not HearNoEvil
            State.Reset();
            return false;
        }

        // Key joint indices to test: Wrist (0), Thumb Tip (4), Index Tip (8), Middle Tip (12), Ring Tip (16), Pinky Tip (20), Knuckles (5, 9, 17)
        int[] probeIndices = [0, 4, 8, 12, 16, 20, 5, 9, 17];

        // 1. Verify that two distinct hands are covering the left and right ears respectively
        bool inEarPose = false;
        for (int i = 0; i < hands.Count; i++)
        {
            for (int j = 0; j < hands.Count; j++)
            {
                if (i == j)
                {
                    continue;
                }

                bool leftCovered = IsHandNearTarget(hands[i], State.LastLeftEar, _earRadius, probeIndices);
                bool rightCovered = IsHandNearTarget(hands[j], State.LastRightEar, _earRadius, probeIndices);

                if (leftCovered && rightCovered)
                {
                    inEarPose = true;
                    break;
                }
            }

            if (inEarPose)
            {
                break;
            }
        }

        if (!inEarPose)
        {
            State.Reset();
            return false;
        }

        // 2. The hands must stay at the ears for the required time without a longer interruption
        State.SinceLastProximity.Restart();
        State.IsInProximity = true;

        if (!isHolding)
        {
            State.HoldTimer.Restart();
            return false;
        }

        if (State.HoldDurationSeconds < State.RequiredHoldSeconds)
        {
            return false;
        }

        State.SinceLastToggle.Restart();
        State.Reset();
        return true;
    }

    private static bool IsHandNearTarget(
        TrackedHand hand,
        Vector2 target,
        float radius,
        int[] probeIndices)
    {
        for (int p = 0; p < probeIndices.Length; p++)
        {
            int jointIdx = probeIndices[p];
            if (jointIdx >= hand.SmoothedLandmarks2D.Length)
            {
                continue;
            }

            Vector2 joint = hand.SmoothedLandmarks2D[jointIdx];
            if (Vector2.Distance(joint, target) <= radius)
            {
                return true;
            }
        }

        RectangleF box = hand.BoundingBox;
        Vector2 boxCenter = new(box.X + box.Width / 2f, box.Y + box.Height / 2f);
        return Vector2.Distance(boxCenter, target) <= radius * 1.25f;
    }
}
