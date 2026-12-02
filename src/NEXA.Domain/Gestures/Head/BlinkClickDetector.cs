using System;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Face;

namespace NEXA.Domain.Gestures.Head;

/// <summary>
/// Clicks when both eyes were closed a little longer than a blink and then open again.
/// <para>
/// <b>Never a normal blink:</b> Normal blinks last about 100 to 300 ms, so a click needs at least
/// <see cref="MinClosed"/>. Eyes that stay closed longer than <see cref="MaxClosed"/>, for example to rest, do not
/// click either. The click comes when the eyes open again, so it never comes twice.
/// </para>
/// </summary>
/// <param name="time">The source of the time.</param>
public sealed class BlinkClickDetector(TimeProvider time)
{
    /// <summary>
    /// Below this openness, the eyes count as closed.
    /// </summary>
    public const float ClosedBelow = 0.15f;

    /// <summary>
    /// Above this openness, closed eyes count as open again. The gap avoids flickering.
    /// </summary>
    public const float OpenAbove = 0.2f;

    /// <summary>
    /// The shortest closing that clicks.
    /// </summary>
    public static readonly TimeSpan MinClosed = TimeSpan.FromMilliseconds(400);

    /// <summary>
    /// The longest closing that clicks.
    /// </summary>
    public static readonly TimeSpan MaxClosed = TimeSpan.FromMilliseconds(1500);

    private readonly GestureTimer _closed = new(time);

    /// <summary>
    /// Gets a value indicating whether the eyes are closed at the moment.
    /// </summary>
    public bool AreClosed { get; private set; }

    /// <summary>
    /// Gets how long the eyes have been closed, or zero.
    /// </summary>
    public TimeSpan ClosedFor => AreClosed ? _closed.Elapsed : TimeSpan.Zero;

    /// <summary>
    /// Updates the detector with the face of the current frame.
    /// </summary>
    /// <param name="face">The face, or <c>null</c> if there is none.</param>
    /// <returns><c>true</c> if the opening eyes click now.</returns>
    public bool Update(TrackedFace? face)
    {
        if (face == null)
        {
            Reset();
            return false;
        }

        float openness = FaceMeasurements.GetEyeOpenness(face);
        if (!AreClosed)
        {
            if (openness < ClosedBelow)
            {
                AreClosed = true;
                _closed.Restart();
            }

            return false;
        }

        if (openness <= OpenAbove)
        {
            return false;
        }

        TimeSpan closed = _closed.Elapsed;
        Reset();
        return closed >= MinClosed && closed <= MaxClosed;
    }

    /// <summary>
    /// Forgets closed eyes, for example when the face disappears.
    /// </summary>
    public void Reset()
    {
        AreClosed = false;
        _closed.Reset();
    }
}
