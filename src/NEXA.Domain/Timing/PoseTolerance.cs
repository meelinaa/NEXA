using System;

namespace NEXA.Domain.Timing;

/// <summary>
/// Ignores short interruptions of a pose. Single frames can be recognized incorrectly, for example while the hand
/// moves. Otherwise, they would cancel gestures that take several frames.
/// </summary>
/// <param name="time">The source of the time.</param>
public sealed class PoseTolerance(TimeProvider time)
{
    /// <summary>
    /// The longest interruption that is ignored.
    /// </summary>
    public static readonly TimeSpan MaxGap = TimeSpan.FromMilliseconds(150);

    private readonly GestureTimer _sinceLastVisible = new(time);

    /// <summary>
    /// Processes the current frame.
    /// </summary>
    /// <param name="isVisible">Whether the pose is visible in this frame.</param>
    /// <returns><c>true</c> if the pose is visible now, or if it was visible a moment ago.</returns>
    public bool Update(bool isVisible)
    {
        if (isVisible)
        {
            _sinceLastVisible.Restart();
        }

        return _sinceLastVisible.IsWithin(MaxGap);
    }

    /// <summary>
    /// Forgets the pose, so that the next interruption is not ignored.
    /// </summary>
    public void Reset()
    {
        _sinceLastVisible.Reset();
    }
}
