using System;
using System.Drawing;
using System.Numerics;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Face;

namespace NEXA.Domain.Gestures.Head;

/// <summary>
/// Moves the pointer with the head. The direction at the start counts as the middle of the screen.
/// <para>
/// <b>Range:</b> Turning the head by <see cref="Range"/> to one side reaches the edge of the screen. A small dead zone
/// and a smoothing keep the pointer still while the head rests.
/// </para>
/// </summary>
/// <param name="time">The source of the time.</param>
public sealed class HeadPointer(TimeProvider time)
{
    /// <summary>
    /// The change of direction from the middle to the edge of the screen.
    /// </summary>
    public const float Range = 0.12f;

    /// <summary>
    /// How strongly a new position counts. Lower values smooth more.
    /// </summary>
    public const float Smoothing = 0.3f;

    /// <summary>
    /// How long the head is measured at the start to find the middle.
    /// </summary>
    public static readonly TimeSpan CenterTime = TimeSpan.FromMilliseconds(500);

    private readonly GestureTimer _centering = new(time);
    private Vector2 _centerSum;
    private int _centerCount;
    private Vector2? _center;
    private Vector2? _smoothed;

    /// <summary>
    /// Gets a value indicating whether the middle is known, so that the pointer moves.
    /// </summary>
    public bool IsCentered => _center != null;

    /// <summary>
    /// Updates the pointer with the face of the current frame.
    /// </summary>
    /// <param name="face">The face, or <c>null</c> if there is none.</param>
    /// <param name="screen">The screen on which the pointer moves.</param>
    /// <returns>The position of the pointer, or <c>null</c> while the middle is measured or without a face.</returns>
    public Point? Update(TrackedFace? face, Rectangle screen)
    {
        if (face == null)
        {
            _smoothed = null;
            return null;
        }

        Vector2 direction = FaceMeasurements.GetDirection(face);
        if (_center is not { } center)
        {
            if (!_centering.IsRunning)
            {
                _centering.Restart();
            }

            _centerSum += direction;
            _centerCount++;
            if (_centering.IsWithin(CenterTime))
            {
                return null;
            }

            _center = _centerSum / _centerCount;
            return null;
        }

        Vector2 offset = (direction - center) / Range;
        Vector2 target = new(Math.Clamp(offset.X, -1f, 1f), Math.Clamp(offset.Y, -1f, 1f));
        _smoothed = _smoothed is { } previous ? Vector2.Lerp(previous, target, Smoothing) : target;

        return new Point(
            screen.X + (int)Math.Round((_smoothed.Value.X + 1f) / 2f * (screen.Width - 1)),
            screen.Y + (int)Math.Round((_smoothed.Value.Y + 1f) / 2f * (screen.Height - 1)));
    }

    /// <summary>
    /// Measures the middle again with the next frames.
    /// </summary>
    public void Recenter()
    {
        _center = null;
        _smoothed = null;
        _centerSum = Vector2.Zero;
        _centerCount = 0;
        _centering.Reset();
    }
}
