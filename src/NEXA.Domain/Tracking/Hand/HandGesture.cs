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
    /// All fingers are folded. The thumb does not matter, unless it points up.
    /// </summary>
    Fist,

    /// <summary>
    /// An open hand that points up. All fingers are extended, and the thumb does not matter.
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
    /// Only the index finger is extended, and the other fingers are folded.
    /// </summary>
    Pointing,

    /// <summary>
    /// The thumb and index finger are extended, and the other fingers are folded.
    /// </summary>
    L,

    /// <summary>
    /// The index and middle finger are extended, and the ring and little finger are folded.
    /// </summary>
    Peace,

    /// <summary>
    /// The thumb and the index fingertip touch, and at least one of the other fingers is extended.
    /// </summary>
    Pinch,

    /// <summary>
    /// The tip of the extended index finger touches the thumb, and no other finger is extended.
    /// </summary>
    PinchClosed,

    /// <summary>
    /// The index and little finger are extended, and the fingers between them are folded.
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
