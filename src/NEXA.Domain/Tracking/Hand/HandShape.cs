using System;

namespace NEXA.Domain.Tracking.Hand;

/// <summary>
/// Describes which fingers of a hand are extended or folded. All gestures use these rules.
/// <para>
/// <b>Where the limits come from:</b> They were set with 16,476 hands from the validation data of HaGRIDv2, a public
/// dataset with 33 gestures. They were then checked once with 16,315 hands of other people from its test data.
/// The README contains the results.
/// </para>
/// <para>
/// <b>Distance to the camera:</b> All values are ratios of two distances, so the size of the hand does not matter.
/// </para>
/// </summary>
/// <param name="Thumb">The thumb.</param>
/// <param name="Index">The index finger.</param>
/// <param name="Middle">The middle finger.</param>
/// <param name="Ring">The ring finger.</param>
/// <param name="Pinky">The little finger.</param>
public readonly record struct HandShape(
    FingerState Thumb,
    FingerState Index,
    FingerState Middle,
    FingerState Ring,
    FingerState Pinky)
{
    /// <summary>
    /// A finger is extended if its tip is farther away from the wrist than its middle joint by more than this factor.
    /// In the validation data, 99 % of the extended fingers reached at least 1.24.
    /// </summary>
    public const double ExtendedLimit = 1.15;

    /// <summary>
    /// A finger is folded below this factor. In the validation data, 95 % of the folded fingers reached at most 0.85.
    /// </summary>
    public const double FoldedLimit = 0.95;

    /// <summary>
    /// The thumb is spread if its tip is farther away from the base of the little finger than its own base joint, by
    /// more than this factor. The tip must also be farther away than the palm size multiplied by this factor.
    /// Otherwise, some pointing hands that are turned sideways would look like an L.
    /// </summary>
    public const double SpreadThumbLimit = 1.15;

    /// <summary>
    /// The thumb lies across the palm below this factor.
    /// </summary>
    public const double FoldedThumbLimit = 0.95;

    /// <summary>
    /// Gets a value indicating whether all fingers are extended. The thumb does not matter.
    /// </summary>
    public bool IsOpen => this is
    {
        Index: FingerState.Extended,
        Middle: FingerState.Extended,
        Ring: FingerState.Extended,
        Pinky: FingerState.Extended
    };

    /// <summary>
    /// Gets a value indicating whether all fingers are folded. The thumb does not matter.
    /// </summary>
    public bool IsFist => this is
    {
        Index: FingerState.Folded,
        Middle: FingerState.Folded,
        Ring: FingerState.Folded,
        Pinky: FingerState.Folded
    };

    /// <summary>
    /// Gets a value indicating whether at least one finger is extended. The thumb does not matter.
    /// </summary>
    public bool HasExtendedFinger =>
        Index == FingerState.Extended ||
        Middle == FingerState.Extended ||
        Ring == FingerState.Extended ||
        Pinky == FingerState.Extended;

    /// <summary>
    /// Determines the shape of a hand.
    /// </summary>
    /// <param name="hand">The hand.</param>
    /// <returns>The state of each finger.</returns>
    public static HandShape Of(TrackedHand hand)
    {
        return new HandShape(
            GetThumb(hand),
            GetFinger(hand, middleJoint: 6, tip: 8),
            GetFinger(hand, middleJoint: 10, tip: 12),
            GetFinger(hand, middleJoint: 14, tip: 16),
            GetFinger(hand, middleJoint: 18, tip: 20));
    }

    private static FingerState GetFinger(TrackedHand hand, int middleJoint, int tip)
    {
        double tipDistance = hand.Distance(tip, 0);
        double jointDistance = hand.Distance(middleJoint, 0);

        if (tipDistance > jointDistance * ExtendedLimit)
        {
            return FingerState.Extended;
        }

        return tipDistance < jointDistance * FoldedLimit ? FingerState.Folded : FingerState.HalfFolded;
    }

    private static FingerState GetThumb(TrackedHand hand)
    {
        double tipDistance = hand.Distance(4, 17);
        double jointDistance = hand.Distance(2, 17);
        double palmSize = hand.Distance(0, 9);

        if (tipDistance > jointDistance * SpreadThumbLimit && tipDistance > palmSize * SpreadThumbLimit)
        {
            return FingerState.Extended;
        }

        return tipDistance < jointDistance * FoldedThumbLimit ? FingerState.Folded : FingerState.HalfFolded;
    }
}
