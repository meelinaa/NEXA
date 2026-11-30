using System.Diagnostics.CodeAnalysis;

namespace NEXA.Domain.Abstractions;

/// <summary>
/// Decides which gesture may interrupt another one. A gesture can only interrupt gestures with a lower priority.
/// </summary>
public enum GesturePriority
{
    /// <summary>
    /// Gestures with one hand, such as scrolling or changing the volume.
    /// </summary>
    OneHand = 0,

    /// <summary>
    /// The mouse pointer. It can interrupt the other gestures with one hand.
    /// </summary>
    [SuppressMessage("Naming", "CA1720", Justification = "This is the mouse pointer, not a pointer type.")]
    Pointer = 1,

    /// <summary>
    /// Gestures with both hands. They can also interrupt the pointer. Otherwise, two pointing hands would only
    /// move the pointer and could never maximize a window.
    /// </summary>
    TwoHands = 2,

    /// <summary>
    /// A window that is being held. No other gesture can interrupt it.
    /// </summary>
    Exclusive = 3
}
