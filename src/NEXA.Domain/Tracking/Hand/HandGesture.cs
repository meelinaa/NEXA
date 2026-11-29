namespace NEXA.Domain.Tracking.Hand;

/// <summary>
/// The pose of a single hand. <see cref="HandGestureClassifier"/> recognizes it.
/// </summary>
public enum HandGesture
{
    /// <summary>
    /// The hand has not been classified yet, or it is too small.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// The hand shows none of the other poses, for example while it changes from one pose to another.
    /// </summary>
    Other,

    /// <summary>
    /// All fingers are folded.
    /// </summary>
    Fist,

    /// <summary>
    /// An open hand that points up.
    /// </summary>
    HandUp,

    /// <summary>
    /// An open hand that points down or to the side.
    /// </summary>
    HandDown,

    /// <summary>
    /// An open hand that is tilted, so that it neither clearly points up nor down.
    /// </summary>
    OpenPalm,

    /// <summary>
    /// Only the index finger is extended.
    /// </summary>
    Pointing,

    /// <summary>
    /// The index finger is extended, and the thumb is spread far to the side.
    /// </summary>
    L,

    /// <summary>
    /// The index and middle finger are extended.
    /// </summary>
    Peace,

    /// <summary>
    /// The thumb and the index fingertip touch, and at least one of the other fingers is extended.
    /// </summary>
    Pinch,

    /// <summary>
    /// The thumb and the index fingertip touch, and the other fingers are folded.
    /// </summary>
    PinchClosed,

    /// <summary>
    /// The index and little finger are extended.
    /// </summary>
    Rock,

    /// <summary>
    /// An open hand with a gap between the middle and the ring finger.
    /// </summary>
    Spock,

    /// <summary>
    /// The thumb points up, and the other fingers are folded.
    /// </summary>
    ThumbsUp
}
