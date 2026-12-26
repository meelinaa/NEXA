using System;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures.Mouse;

/// <summary>
/// Decides whether the user is pointing. This is the only place where this decision is made.
/// <para>
/// A single misdetected frame neither starts nor stops the pointer. Otherwise, it could interrupt another gesture
/// or cancel a click that is in progress.
/// </para>
/// </summary>
/// <param name="time">The source of the time.</param>
public sealed class PointerActivation(TimeProvider time)
{
    /// <summary>
    /// The number of consecutive frames with a pointing hand after which the pointer starts.
    /// </summary>
    public const int FramesToStart = 2;

    /// <summary>
    /// The time without a pointing hand after which the pointer stops.
    /// </summary>
    public static readonly TimeSpan TimeToStop = TimeSpan.FromMilliseconds(120);

    private readonly GestureTimer _sinceLastPointing = new(time);
    private int _pointingFrames;

    /// <summary>
    /// Gets a value indicating whether the pointer is active. This stays <c>true</c> during short interruptions.
    /// </summary>
    public bool IsActive { get; private set; }

    /// <summary>
    /// Returns whether the hand shows a pose that controls the pointer.
    /// </summary>
    /// <param name="hand">The hand to check.</param>
    /// <returns><c>true</c> for a pointing or pinching hand.</returns>
    public static bool IsPointingPose(TrackedHand hand)
    {
        return hand.Gesture is HandGesture.Pointing or HandGesture.Pinch or HandGesture.PinchClosed;
    }

    /// <summary>
    /// Processes the hand of the current frame.
    /// </summary>
    /// <param name="hand">The primary hand, or <c>null</c> if none is visible.</param>
    /// <returns><c>true</c> if the pointer is active and the hand is pointing in this frame, so its position can be used.</returns>
    public bool Update(TrackedHand? hand)
    {
        if (hand != null && IsPointingPose(hand))
        {
            _pointingFrames++;
            _sinceLastPointing.Restart();
            IsActive = IsActive || _pointingFrames >= FramesToStart;
            return IsActive;
        }

        _pointingFrames = 0;
        IsActive = IsActive && _sinceLastPointing.IsWithin(TimeToStop);
        return false;
    }

    /// <summary>
    /// Stops the pointer immediately.
    /// </summary>
    public void Reset()
    {
        IsActive = false;
        _pointingFrames = 0;
        _sinceLastPointing.Reset();
    }
}
