namespace NEXA.Domain.Tracking.Hand;

/// <summary>
/// Describes a single finger.
/// </summary>
public enum FingerState
{
    /// <summary>
    /// The finger is neither clearly extended nor clearly folded, for example in a half-closed hand.
    /// </summary>
    HalfFolded = 0,

    /// <summary>
    /// The finger is extended. The thumb is spread away from the hand.
    /// </summary>
    Extended,

    /// <summary>
    /// The finger is folded. The thumb lies across the palm.
    /// </summary>
    Folded
}
