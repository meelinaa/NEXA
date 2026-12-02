using System;
using System.Numerics;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures.Media;

/// <summary>
/// Recognizes a fist whose thumb points to the side. To the right, it plays the next title, to the left the previous one.
/// <para>
/// <b>Once per tilt:</b> The thumb must point to the side for <see cref="HoldTime"/>. After that, nothing happens until
/// the thumb has pointed elsewhere for <see cref="ReleaseTime"/>, no matter how long it stays tilted.
/// </para>
/// </summary>
public sealed class TrackSkipDetector
{
    /// <summary>
    /// How much more the thumb must point to the side than up or down. 2 means at most about 27 degrees from the
    /// horizontal.
    /// </summary>
    public const double MinSidewaysRatio = 2.0;

    /// <summary>
    /// How long the thumb must point to the side.
    /// </summary>
    public static readonly TimeSpan HoldTime = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// How long the thumb must point elsewhere before the next title can be chosen.
    /// </summary>
    public static readonly TimeSpan ReleaseTime = TimeSpan.FromMilliseconds(300);

    private readonly GestureTimer _hold;
    private readonly GestureTimer _release;
    private TrackDirection? _heldDirection;
    private bool _waitsForRelease;

    /// <summary>
    /// Initializes a new instance of the <see cref="TrackSkipDetector"/> class.
    /// </summary>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    public TrackSkipDetector(TimeProvider? time = null)
    {
        TimeProvider source = time ?? TimeProvider.System;
        _hold = new GestureTimer(source);
        _release = new GestureTimer(source);
        SinceLastSkip = new GestureTimer(source);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the gesture is switched on.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets the direction in which the thumb points now, or <c>null</c> if it does not point to the side.
    /// </summary>
    public TrackDirection? CurrentDirection { get; private set; }

    /// <summary>
    /// Gets how far the hold has progressed, from 0 to 1.
    /// </summary>
    public float Progress => _heldDirection != null && !_waitsForRelease
        ? (float)Math.Min(1.0, _hold.Elapsed / HoldTime)
        : 0f;

    /// <summary>
    /// Gets the position of the thumb tip in the last frame with a tilted thumb.
    /// </summary>
    public Vector2 ThumbTip { get; private set; }

    /// <summary>
    /// Gets the direction of the last change of title, or <c>null</c> if there was none.
    /// </summary>
    public TrackDirection? LastSkip { get; private set; }

    /// <summary>
    /// Gets the time since the last change of title.
    /// </summary>
    public GestureTimer SinceLastSkip { get; }

    /// <summary>
    /// Returns the direction in which the thumb of a fist points.
    /// </summary>
    /// <param name="hand">The hand.</param>
    /// <returns>The direction, or <c>null</c> if the hand is no fist or the thumb does not point to the side.</returns>
    public static TrackDirection? GetThumbDirection(TrackedHand hand)
    {
        HandShape shape = HandShape.Of(hand);
        if (!shape.IsFist || shape.Thumb != FingerState.Extended)
        {
            return null;
        }

        Vector2 thumb = hand.SmoothedLandmarks2D[4] - hand.SmoothedLandmarks2D[2];
        if (Math.Abs(thumb.X) < MinSidewaysRatio * Math.Abs(thumb.Y))
        {
            return null;
        }

        return thumb.X > 0 ? TrackDirection.Next : TrackDirection.Previous;
    }

    /// <summary>
    /// Updates the gesture with the hand of the current frame.
    /// </summary>
    /// <param name="hand">The primary hand, or <c>null</c> if there is none.</param>
    /// <returns>The title to play, or <c>null</c> if the title stays the same.</returns>
    public TrackDirection? Update(TrackedHand? hand)
    {
        CurrentDirection = Enabled && hand != null ? GetThumbDirection(hand) : null;
        if (CurrentDirection is not { } direction)
        {
            _heldDirection = null;
            _hold.Reset();
            if (!_release.IsRunning)
            {
                _release.Restart();
            }

            if (!_release.IsWithin(ReleaseTime))
            {
                _waitsForRelease = false;
            }

            return null;
        }

        ThumbTip = hand!.SmoothedLandmarks2D[4];
        _release.Reset();
        if (direction != _heldDirection)
        {
            _heldDirection = direction;
            _hold.Restart();
        }

        if (_waitsForRelease || _hold.IsWithin(HoldTime))
        {
            return null;
        }

        _waitsForRelease = true;
        LastSkip = direction;
        SinceLastSkip.Restart();
        return direction;
    }

    /// <summary>
    /// Ends a hold that has not been completed. A tilted thumb must still be released before the next change.
    /// </summary>
    public void Suspend()
    {
        CurrentDirection = null;
        _heldDirection = null;
        _hold.Reset();
    }
}

/// <summary>
/// The title to play.
/// </summary>
public enum TrackDirection
{
    /// <summary>
    /// The previous title.
    /// </summary>
    Previous,

    /// <summary>
    /// The next title.
    /// </summary>
    Next
}
