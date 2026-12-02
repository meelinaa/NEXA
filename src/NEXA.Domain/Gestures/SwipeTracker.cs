using System;
using System.Collections.Generic;
using System.Numerics;

namespace NEXA.Domain.Gestures;

/// <summary>
/// Measures how far a hand has moved within a short time, in palm sizes. Swipe gestures use it.
/// </summary>
/// <param name="time">The source of the time.</param>
/// <param name="window">The time in which the movement is measured.</param>
public sealed class SwipeTracker(TimeProvider time, TimeSpan window)
{
    private readonly Queue<(Vector2 Position, long Time)> _history = new();

    /// <summary>
    /// Gets the time in which the movement is measured.
    /// </summary>
    public TimeSpan Window { get; } = window;

    /// <summary>
    /// Adds the position of the current frame.
    /// </summary>
    /// <param name="position">The position of the hand, for example the center of the palm.</param>
    /// <param name="palmSize">The size of the palm in pixels.</param>
    /// <returns>The movement since the oldest position within <see cref="Window"/>, in palm sizes.</returns>
    public Vector2 Add(Vector2 position, double palmSize)
    {
        long now = time.GetTimestamp();
        _history.Enqueue((position, now));
        while (time.GetElapsedTime(_history.Peek().Time, now) > Window)
        {
            _history.Dequeue();
        }

        return (position - _history.Peek().Position) / (float)Math.Max(1.0, palmSize);
    }

    /// <summary>
    /// Forgets all positions, so that the next movement starts from zero.
    /// </summary>
    public void Clear()
    {
        _history.Clear();
    }
}
