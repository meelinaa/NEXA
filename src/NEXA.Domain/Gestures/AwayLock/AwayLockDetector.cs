using System;
using NEXA.Domain.Timing;

namespace NEXA.Domain.Gestures.AwayLock;

/// <summary>
/// Decides when the PC is locked because nobody sits in front of it.
/// <para>
/// <b>Away:</b> Nobody counts as away while a face or a hand is visible, or while the mouse or the keyboard is used. NEXA
/// does not recognize whose face it is.
/// </para>
/// <para>
/// <b>Never by mistake:</b> Without camera images, after a gap between images and with an image without content (for
/// example a covered camera), the time starts again. After locking, nothing happens until someone is visible again.
/// </para>
/// </summary>
/// <param name="time">The source of the time.</param>
/// <param name="awayTime">How long nobody must be there before the countdown starts.</param>
/// <param name="countdown">How long the visible countdown lasts.</param>
public sealed class AwayLockDetector(TimeProvider time, TimeSpan awayTime, TimeSpan countdown)
{
    /// <summary>
    /// The longest time between two images. A longer gap means that the camera failed, so the time starts again.
    /// </summary>
    public static readonly TimeSpan MaxFrameGap = TimeSpan.FromSeconds(1);

    private readonly GestureTimer _sinceSeen = new(time);
    private readonly GestureTimer _sinceLastFrame = new(time);

    /// <summary>
    /// Gets or sets a value indicating whether the PC is locked when nobody is there.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets how long nobody must be there before the countdown starts.
    /// </summary>
    public TimeSpan AwayTime { get; } = awayTime;

    /// <summary>
    /// Gets how long the visible countdown lasts.
    /// </summary>
    public TimeSpan Countdown { get; } = countdown;

    /// <summary>
    /// Gets the current state.
    /// </summary>
    public AwayState State { get; private set; } = AwayState.Present;

    /// <summary>
    /// Gets how long nobody has been there.
    /// </summary>
    public TimeSpan AwayFor { get; private set; }

    /// <summary>
    /// Gets the time until the PC is locked. It is only shorter than <see cref="Countdown"/> during the countdown.
    /// </summary>
    public TimeSpan Remaining => State == AwayState.Countdown ? AwayTime + Countdown - AwayFor : Countdown;

    /// <summary>
    /// Updates the state with the current image.
    /// </summary>
    /// <param name="someoneVisible">Whether a face or a hand is visible.</param>
    /// <param name="imageHasContent">Whether the image shows something. A black or uniform image does not count.</param>
    /// <param name="idleTime">The time since the last input with the mouse or the keyboard.</param>
    /// <returns><c>true</c> if the PC must be locked now.</returns>
    public bool Update(bool someoneVisible, bool imageHasContent, TimeSpan idleTime)
    {
        bool hasGap = _sinceLastFrame.IsRunning && _sinceLastFrame.Elapsed > MaxFrameGap;
        _sinceLastFrame.Restart();

        if (!Enabled || someoneVisible)
        {
            SetPresent();
            return false;
        }

        if (State == AwayState.Locked)
        {
            return false;
        }

        if (!imageHasContent || hasGap || !_sinceSeen.IsRunning)
        {
            SetPresent();
            return false;
        }

        AwayFor = idleTime < _sinceSeen.Elapsed ? idleTime : _sinceSeen.Elapsed;
        if (AwayFor < AwayTime)
        {
            State = AwayState.Away;
            return false;
        }

        if (AwayFor < AwayTime + Countdown)
        {
            State = AwayState.Countdown;
            return false;
        }

        State = AwayState.Locked;
        return true;
    }

    /// <summary>
    /// Starts the time again with the next image, for example after the emergency stop. A locked PC stays locked until
    /// someone is visible.
    /// </summary>
    public void Suspend()
    {
        if (State != AwayState.Locked)
        {
            State = AwayState.Present;
            AwayFor = TimeSpan.Zero;
            _sinceSeen.Reset();
        }
    }

    private void SetPresent()
    {
        State = AwayState.Present;
        AwayFor = TimeSpan.Zero;
        _sinceSeen.Restart();
    }
}

/// <summary>
/// Whether someone sits in front of the PC.
/// </summary>
public enum AwayState
{
    /// <summary>
    /// Someone is there, or the time has just started again.
    /// </summary>
    Present,

    /// <summary>
    /// Nobody is there, but not long enough for the countdown.
    /// </summary>
    Away,

    /// <summary>
    /// The visible countdown runs. Any face, hand or input ends it.
    /// </summary>
    Countdown,

    /// <summary>
    /// The PC was locked. NEXA waits until someone is visible again.
    /// </summary>
    Locked
}
