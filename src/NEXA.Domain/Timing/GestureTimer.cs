using System;

namespace NEXA.Domain.Timing;

/// <summary>
/// A stopwatch that takes its time from a <see cref="TimeProvider"/>.
/// <para>
/// <b>Why it exists:</b> Tests can move the time forward instead of waiting. Unlike <c>DateTime.Now</c>,
/// the measured time is also not affected when the system clock changes.
/// </para>
/// </summary>
/// <param name="time">The source of the time.</param>
public sealed class GestureTimer(TimeProvider time)
{
    private long? _startedAt;

    /// <summary>
    /// Gets a value indicating whether the timer has been started.
    /// </summary>
    public bool IsRunning => _startedAt.HasValue;

    /// <summary>
    /// Gets the time since the last start, or zero if the timer is not running.
    /// </summary>
    public TimeSpan Elapsed => _startedAt is long startedAt ? time.GetElapsedTime(startedAt) : TimeSpan.Zero;

    /// <summary>
    /// Returns whether the timer was started no longer ago than the given duration.
    /// </summary>
    /// <param name="duration">The longest accepted time since the start.</param>
    /// <returns><c>true</c> if the timer is running and the duration has not been exceeded.</returns>
    public bool IsWithin(TimeSpan duration)
    {
        return IsRunning && Elapsed <= duration;
    }

    /// <summary>
    /// Returns how much of the duration has passed. This is useful for animations.
    /// </summary>
    /// <param name="duration">The total duration.</param>
    /// <param name="progress">The progress from 0 to 1.</param>
    /// <returns><c>true</c> while the timer is running and the duration has not been reached.</returns>
    public bool TryGetProgress(TimeSpan duration, out float progress)
    {
        progress = (float)(Elapsed / duration);
        return IsRunning && progress < 1f;
    }

    /// <summary>
    /// Starts the timer at zero.
    /// </summary>
    public void Restart()
    {
        _startedAt = time.GetTimestamp();
    }

    /// <summary>
    /// Stops the timer and sets it back to zero.
    /// </summary>
    public void Reset()
    {
        _startedAt = null;
    }
}
