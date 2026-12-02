using System;
using System.Numerics;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures.Desktop;

/// <summary>
/// Recognizes a quick sideways swipe with three fingers, which switches the virtual desktop of Windows.
/// <para>
/// <b>Direction:</b> As on a touchpad, a swipe to the left shows the desktop on the right, and a swipe to the right
/// shows the one on the left.
/// </para>
/// </summary>
public sealed class DesktopSwipeDetector
{
    /// <summary>
    /// The shortest swipe within <see cref="SwipeTime"/>, in palm sizes.
    /// </summary>
    public const double MinSwipeDistance = 0.8;

    /// <summary>
    /// The largest vertical movement during a swipe, in palm sizes.
    /// </summary>
    public const double MaxVerticalDrift = 0.45;

    /// <summary>
    /// The time in which the swipe must happen.
    /// </summary>
    public static readonly TimeSpan SwipeTime = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// The pause after a switch, so that one swipe switches only once.
    /// </summary>
    public static readonly TimeSpan Cooldown = TimeSpan.FromMilliseconds(800);

    private readonly SwipeTracker _swipe;

    /// <summary>
    /// Initializes a new instance of the <see cref="DesktopSwipeDetector"/> class.
    /// </summary>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    public DesktopSwipeDetector(TimeProvider? time = null)
    {
        TimeProvider source = time ?? TimeProvider.System;
        _swipe = new SwipeTracker(source, SwipeTime);
        SinceLastSwitch = new GestureTimer(source);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the gesture is switched on.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets a value indicating whether a hand with three fingers is visible.
    /// </summary>
    public bool IsThreeFingers { get; private set; }

    /// <summary>
    /// Gets the direction of the last switch, or <c>null</c> if there was none.
    /// </summary>
    public DesktopDirection? LastDirection { get; private set; }

    /// <summary>
    /// Gets the movement of the hand within <see cref="SwipeTime"/>, in palm sizes. The practice uses it for its hints.
    /// </summary>
    public Vector2 Movement { get; private set; }

    /// <summary>
    /// Gets the palm center at the last switch.
    /// </summary>
    public Vector2 LastPosition { get; private set; }

    /// <summary>
    /// Gets the time since the last switch.
    /// </summary>
    public GestureTimer SinceLastSwitch { get; }

    /// <summary>
    /// Gets a value indicating whether a switch was just made, so that no other one follows.
    /// </summary>
    public bool InCooldown => SinceLastSwitch.IsWithin(Cooldown);

    /// <summary>
    /// Checks whether the index, middle and ring finger are extended and the little finger is not.
    /// </summary>
    /// <param name="hand">The hand.</param>
    /// <returns><c>true</c> for three fingers.</returns>
    public static bool HasThreeFingers(TrackedHand hand) => HandShape.Of(hand) is
    {
        Index: FingerState.Extended,
        Middle: FingerState.Extended,
        Ring: FingerState.Extended,
        Pinky: not FingerState.Extended
    };

    /// <summary>
    /// Updates the gesture with the hand of the current frame.
    /// </summary>
    /// <param name="hand">The primary hand, or <c>null</c> if there is none.</param>
    /// <returns>The desktop to show, or <c>null</c> if the desktop stays the same.</returns>
    public DesktopDirection? Update(TrackedHand? hand)
    {
        IsThreeFingers = Enabled && hand != null && HasThreeFingers(hand);
        if (!IsThreeFingers || InCooldown)
        {
            _swipe.Clear();
            Movement = Vector2.Zero;
            return null;
        }

        Vector2 movement = _swipe.Add(hand!.PalmCenter, hand.PalmSize);
        Movement = movement;
        if (Math.Abs(movement.X) < MinSwipeDistance || Math.Abs(movement.Y) > MaxVerticalDrift)
        {
            return null;
        }

        LastDirection = movement.X < 0 ? DesktopDirection.Right : DesktopDirection.Left;
        LastPosition = hand.PalmCenter;
        SinceLastSwitch.Restart();
        return LastDirection;
    }

    /// <summary>
    /// Forgets the movement so far. The pause after a switch keeps running.
    /// </summary>
    public void Suspend()
    {
        IsThreeFingers = false;
        _swipe.Clear();
    }
}

/// <summary>
/// The virtual desktop to show.
/// </summary>
public enum DesktopDirection
{
    /// <summary>
    /// The desktop on the left.
    /// </summary>
    Left,

    /// <summary>
    /// The desktop on the right.
    /// </summary>
    Right
}
