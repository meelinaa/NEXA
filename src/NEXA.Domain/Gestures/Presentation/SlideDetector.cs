using System;
using System.Numerics;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures.Presentation;

/// <summary>
/// Controls a presentation: an open hand swiped sideways changes the slide, a held fist blacks the slide out, and the
/// pointing finger moves a light dot.
/// <para>
/// <b>Talking hands:</b> While talking, the hands move a lot. A swipe therefore needs a hand that was already open
/// before (<see cref="ReadyTime"/>), a long and fast movement and little movement up or down.
/// </para>
/// </summary>
public sealed class SlideDetector
{
    /// <summary>
    /// The shortest swipe within <see cref="SwipeTime"/>, in palm sizes.
    /// </summary>
    public const double MinSwipeDistance = 1.0;

    /// <summary>
    /// The largest vertical movement during a swipe, in palm sizes.
    /// </summary>
    public const double MaxVerticalDrift = 0.4;

    /// <summary>
    /// The time in which the swipe must happen.
    /// </summary>
    public static readonly TimeSpan SwipeTime = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// How long the hand must be open before a swipe counts.
    /// </summary>
    public static readonly TimeSpan ReadyTime = TimeSpan.FromMilliseconds(150);

    /// <summary>
    /// The pause after a change of slide, so that one swipe changes only one slide.
    /// </summary>
    public static readonly TimeSpan Cooldown = TimeSpan.FromMilliseconds(700);

    /// <summary>
    /// How long the fist must be held to black out the slide or to show it again.
    /// </summary>
    public static readonly TimeSpan BlackoutHold = TimeSpan.FromMilliseconds(600);

    private readonly SwipeTracker _swipe;
    private readonly GestureTimer _open;
    private readonly GestureTimer _fist;
    private bool _fistUsed;

    /// <summary>
    /// Initializes a new instance of the <see cref="SlideDetector"/> class.
    /// </summary>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    public SlideDetector(TimeProvider? time = null)
    {
        TimeProvider source = time ?? TimeProvider.System;
        _swipe = new SwipeTracker(source, SwipeTime);
        _open = new GestureTimer(source);
        _fist = new GestureTimer(source);
        SinceLastSlide = new GestureTimer(source);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the gesture is switched on.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets the tip of the pointing finger in camera pixels, or <c>null</c> if no finger points.
    /// </summary>
    public Vector2? LightDot { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the slide is blacked out at the moment.
    /// </summary>
    public bool IsBlackedOut { get; private set; }

    /// <summary>
    /// Gets how far the held fist has progressed, from 0 to 1.
    /// </summary>
    public float BlackoutProgress => _fist.IsRunning && !_fistUsed ? (float)Math.Min(1.0, _fist.Elapsed / BlackoutHold) : 0f;

    /// <summary>
    /// Gets the last change of slide, or <c>null</c> if there was none.
    /// </summary>
    public SlideAction? LastAction { get; private set; }

    /// <summary>
    /// Gets the time since the last change of slide.
    /// </summary>
    public GestureTimer SinceLastSlide { get; }

    /// <summary>
    /// Updates the presentation with the hand of the current frame.
    /// </summary>
    /// <param name="hand">The primary hand, or <c>null</c> if there is none.</param>
    /// <returns>What the presentation must do, or <c>null</c>.</returns>
    public SlideAction? Update(TrackedHand? hand)
    {
        if (!Enabled || hand == null)
        {
            Suspend();
            return null;
        }

        HandShape shape = HandShape.Of(hand);
        LightDot = hand.Gesture == HandGesture.Pointing ? hand.SmoothedLandmarks2D[8] : null;
        return UpdateFist(shape.IsFist) ?? UpdateSwipe(hand, shape.IsOpen);
    }

    /// <summary>
    /// Forgets the movement so far. The pause after a change keeps running, and the slide stays blacked out.
    /// </summary>
    public void Suspend()
    {
        LightDot = null;
        _swipe.Clear();
        _open.Reset();
        _fist.Reset();
        _fistUsed = false;
    }

    private SlideAction? UpdateFist(bool isFist)
    {
        if (!isFist)
        {
            _fist.Reset();
            _fistUsed = false;
            return null;
        }

        if (!_fist.IsRunning)
        {
            _fist.Restart();
        }

        if (_fistUsed || _fist.IsWithin(BlackoutHold))
        {
            return null;
        }

        _fistUsed = true;
        IsBlackedOut = !IsBlackedOut;
        return Report(SlideAction.ToggleBlackout);
    }

    private SlideAction? UpdateSwipe(TrackedHand hand, bool isOpen)
    {
        if (!isOpen || SinceLastSlide.IsWithin(Cooldown))
        {
            _swipe.Clear();
            _open.Reset();
            return null;
        }

        if (!_open.IsRunning)
        {
            _open.Restart();
        }

        // A hand that opens while it moves is not a swipe. Only the movement after the hand was open for a moment counts.
        if (_open.IsWithin(ReadyTime))
        {
            _swipe.Clear();
            return null;
        }

        Vector2 movement = _swipe.Add(hand.PalmCenter, hand.PalmSize);
        if (Math.Abs(movement.X) < MinSwipeDistance || Math.Abs(movement.Y) > MaxVerticalDrift)
        {
            return null;
        }

        _swipe.Clear();
        return Report(movement.X < 0 ? SlideAction.Next : SlideAction.Previous);
    }

    private SlideAction Report(SlideAction action)
    {
        LastAction = action;
        SinceLastSlide.Restart();
        return action;
    }
}

/// <summary>
/// What the presentation must do.
/// </summary>
public enum SlideAction
{
    /// <summary>
    /// Show the next slide.
    /// </summary>
    Next,

    /// <summary>
    /// Show the previous slide.
    /// </summary>
    Previous,

    /// <summary>
    /// Black out the slide, or show it again.
    /// </summary>
    ToggleBlackout
}
