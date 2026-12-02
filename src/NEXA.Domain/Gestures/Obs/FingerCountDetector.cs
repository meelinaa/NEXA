using System;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures.Obs;

/// <summary>
/// Recognizes one, two or three extended fingers, counted from the index finger. A count that is held for
/// <see cref="HoldTime"/> chooses the scene with that number, once per hold.
/// </summary>
/// <param name="time">The source of the time.</param>
public sealed class FingerCountDetector(TimeProvider time)
{
    /// <summary>
    /// How long the fingers must be shown.
    /// </summary>
    public static readonly TimeSpan HoldTime = TimeSpan.FromMilliseconds(300);

    private readonly GestureTimer _hold = new(time);
    private int? _held;
    private bool _waitsForChange;

    /// <summary>
    /// Gets or sets a value indicating whether the gesture is switched on.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets the count that is shown now, or <c>null</c>.
    /// </summary>
    public int? Count => _held;

    /// <summary>
    /// Counts the extended fingers: only the index finger is 1, index and middle finger are 2, and index, middle and
    /// ring finger are 3. The little finger must be folded, and every other shape counts as none.
    /// </summary>
    /// <param name="hand">The hand.</param>
    /// <returns>1, 2, 3 or <c>null</c>.</returns>
    public static int? CountFingers(TrackedHand hand)
    {
        HandShape shape = HandShape.Of(hand);
        return shape switch
        {
            { Index: FingerState.Extended, Middle: not FingerState.Extended, Ring: not FingerState.Extended, Pinky: not FingerState.Extended } => 1,
            { Index: FingerState.Extended, Middle: FingerState.Extended, Ring: not FingerState.Extended, Pinky: not FingerState.Extended } => 2,
            { Index: FingerState.Extended, Middle: FingerState.Extended, Ring: FingerState.Extended, Pinky: not FingerState.Extended } => 3,
            _ => null
        };
    }

    /// <summary>
    /// Updates the gesture with the hand of the current frame.
    /// </summary>
    /// <param name="hand">The primary hand, or <c>null</c> if there is none.</param>
    /// <returns>The number of the scene to show, or <c>null</c>.</returns>
    public int? Update(TrackedHand? hand)
    {
        int? count = Enabled && hand != null ? CountFingers(hand) : null;
        if (count != _held)
        {
            _held = count;
            _waitsForChange = false;
            _hold.Restart();
        }

        if (count == null || _waitsForChange || _hold.IsWithin(HoldTime))
        {
            return null;
        }

        _waitsForChange = true;
        return count;
    }

    /// <summary>
    /// Forgets the shown fingers.
    /// </summary>
    public void Reset()
    {
        _held = null;
        _waitsForChange = false;
    }
}
