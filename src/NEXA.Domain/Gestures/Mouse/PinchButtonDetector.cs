using System;
using System.Numerics;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures.Mouse;

/// <summary>
/// Turns pinches of the pointing hand into mouse buttons.
/// <list type="bullet">
/// <item>A short pinch of the thumb and the index finger clicks. Two short pinches click twice at the same place,
/// which is a double click.</item>
/// <item>A pinch held for <see cref="HoldToDrag"/> presses the left button. Opening the pinch releases it.</item>
/// <item>The thumb on the tip of the middle finger clicks with the right button.</item>
/// </list>
/// <para>
/// <b>Safety:</b> The caller must release a pressed button whenever the gesture stops. <see cref="Suspend"/> returns
/// whether that is necessary.
/// </para>
/// </summary>
/// <param name="time">The source of the time.</param>
public sealed class PinchButtonDetector(TimeProvider time)
{
    /// <summary>
    /// The largest distance between two touching fingertips, in palm sizes.
    /// </summary>
    public const double TouchDistance = 0.25;

    /// <summary>
    /// The smallest distance between two fingertips that no longer touch, in palm sizes. It is larger than
    /// <see cref="TouchDistance"/>, so that a trembling pinch does not open and close again and again.
    /// </summary>
    public const double ReleaseDistance = 0.4;

    /// <summary>
    /// How long a pinch must be held to press the button for dragging.
    /// </summary>
    public static readonly TimeSpan HoldToDrag = TimeSpan.FromMilliseconds(350);

    /// <summary>
    /// The longest time between two short pinches of a double click.
    /// </summary>
    public static readonly TimeSpan DoubleClickTime = TimeSpan.FromMilliseconds(450);

    /// <summary>
    /// How long the hand may disappear while dragging. Longer gaps release the button.
    /// </summary>
    public static readonly TimeSpan LostHandTime = TimeSpan.FromMilliseconds(200);

    private readonly GestureTimer _pinch = new(time);
    private readonly GestureTimer _sinceLastTap = new(time);
    private readonly GestureTimer _sinceHandLost = new(time);
    private bool _rightTouching;

    /// <summary>
    /// Gets or sets a value indicating whether pinches press mouse buttons.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets a value indicating whether the thumb and the index finger touch.
    /// </summary>
    public bool IsPinching { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the left button is pressed for dragging.
    /// </summary>
    public bool IsDragging { get; private set; }

    /// <summary>
    /// Gets how far the hold to drag has progressed, from 0 to 1.
    /// </summary>
    public float DragProgress => IsPinching && !IsDragging ? (float)Math.Min(1.0, _pinch.Elapsed / HoldToDrag) : 0f;

    /// <summary>
    /// Gets the point between the thumb and the index finger in the last frame with a pinch.
    /// </summary>
    public Vector2 PinchPoint { get; private set; }

    /// <summary>
    /// Gets the last action, for the feedback.
    /// </summary>
    public MouseButtonAction LastAction { get; private set; }

    /// <summary>
    /// Gets the time since the last action.
    /// </summary>
    public GestureTimer SinceLastAction { get; } = new(time);

    /// <summary>
    /// Checks whether the thumb rests on the tip of the middle finger while the index finger points.
    /// </summary>
    /// <param name="hand">The hand.</param>
    /// <returns><c>true</c> for a right click.</returns>
    public static bool IsRightClickPose(TrackedHand hand)
    {
        double palmSize = Math.Max(1.0, hand.PalmSize);
        HandShape shape = HandShape.Of(hand);

        // A folded middle finger lies near the thumb in every pointing hand, so it must reach out to the thumb
        return shape is { Index: FingerState.Extended, Middle: not FingerState.Folded } &&
               hand.Distance(4, 12) < palmSize * TouchDistance &&
               hand.Distance(4, 8) > palmSize * ReleaseDistance;
    }

    /// <summary>
    /// Updates the buttons with the hand of the current frame.
    /// </summary>
    /// <param name="hand">The pointing hand, or <c>null</c> if no hand points.</param>
    /// <returns>What the mouse must do.</returns>
    public MouseButtonAction Update(TrackedHand? hand)
    {
        if (!Enabled)
        {
            return Suspend() ? Report(MouseButtonAction.Release) : MouseButtonAction.None;
        }

        if (hand == null)
        {
            if (!_sinceHandLost.IsRunning)
            {
                _sinceHandLost.Restart();
            }

            // A short gap of the hand tracking does not end a drag
            return IsDragging && _sinceHandLost.IsWithin(LostHandTime) ? MouseButtonAction.None : EndPinch(allowClick: false);
        }

        _sinceHandLost.Reset();
        double palmSize = Math.Max(1.0, hand.PalmSize);
        double distance = hand.Distance(4, 8);
        bool wasPinching = IsPinching;
        IsPinching = distance < palmSize * (wasPinching ? ReleaseDistance : TouchDistance);

        if (!IsPinching)
        {
            MouseButtonAction ended = wasPinching ? EndPinch(allowClick: true) : MouseButtonAction.None;
            return ended != MouseButtonAction.None ? ended : UpdateRightClick(hand);
        }

        PinchPoint = (hand.SmoothedLandmarks2D[4] + hand.SmoothedLandmarks2D[8]) / 2f;
        if (!wasPinching)
        {
            _pinch.Restart();
        }

        if (!IsDragging && !_pinch.IsWithin(HoldToDrag))
        {
            IsDragging = true;
            return Report(MouseButtonAction.Press);
        }

        return MouseButtonAction.None;
    }

    /// <summary>
    /// Ends everything in progress.
    /// </summary>
    /// <returns><c>true</c> if the left button was pressed and must be released now.</returns>
    public bool Suspend()
    {
        bool wasDragging = IsDragging;
        IsPinching = false;
        IsDragging = false;
        _rightTouching = false;
        _pinch.Reset();
        _sinceHandLost.Reset();
        return wasDragging;
    }

    private MouseButtonAction EndPinch(bool allowClick)
    {
        bool wasDragging = IsDragging;
        IsPinching = false;
        IsDragging = false;
        _pinch.Reset();

        if (wasDragging)
        {
            return Report(MouseButtonAction.Release);
        }

        // A pinch that was held longer has become a drag, so only short pinches arrive here
        if (!allowClick)
        {
            return MouseButtonAction.None;
        }

        bool isSecond = _sinceLastTap.IsWithin(DoubleClickTime) && LastAction == MouseButtonAction.Click;
        _sinceLastTap.Restart();
        return Report(isSecond ? MouseButtonAction.DoubleClick : MouseButtonAction.Click);
    }

    private MouseButtonAction UpdateRightClick(TrackedHand hand)
    {
        if (!IsRightClickPose(hand))
        {
            _rightTouching = _rightTouching && hand.Distance(4, 12) < Math.Max(1.0, hand.PalmSize) * ReleaseDistance;
            return MouseButtonAction.None;
        }

        if (_rightTouching)
        {
            return MouseButtonAction.None;
        }

        _rightTouching = true;
        return Report(MouseButtonAction.RightClick);
    }

    private MouseButtonAction Report(MouseButtonAction action)
    {
        LastAction = action;
        SinceLastAction.Restart();
        return action;
    }
}

/// <summary>
/// What the mouse must do after a pinch.
/// </summary>
public enum MouseButtonAction
{
    /// <summary>
    /// Nothing.
    /// </summary>
    None,

    /// <summary>
    /// A click with the left button.
    /// </summary>
    Click,

    /// <summary>
    /// The second click of a double click. It must happen at the same place as the first one.
    /// </summary>
    DoubleClick,

    /// <summary>
    /// A click with the right button.
    /// </summary>
    RightClick,

    /// <summary>
    /// Press the left button and keep it pressed.
    /// </summary>
    Press,

    /// <summary>
    /// Release the left button.
    /// </summary>
    Release
}
