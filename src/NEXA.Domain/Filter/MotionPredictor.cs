using System;
using System.Numerics;

namespace NEXA.Domain.Filter;

/// <summary>
/// Predicts where the hand will be in a moment, from its position and speed. The camera, the models and the filter
/// all take time, so the pointer is always a little behind the hand. The prediction makes up for part of it.
/// <para>
/// <b>Limited:</b> When the hand stops suddenly, a prediction would shoot past the target. Therefore the lead is limited
/// to <see cref="MaxLead"/>, and a slowing hand uses its slower, current speed at once.
/// </para>
/// </summary>
/// <param name="time">The source of the time.</param>
/// <param name="lead">How far ahead the prediction looks. 0 switches it off.</param>
public sealed class MotionPredictor(TimeProvider time, TimeSpan lead)
{
    /// <summary>
    /// The largest distance between the real and the predicted position, in pixels of the camera image.
    /// </summary>
    public const float MaxLead = 25f;

    /// <summary>
    /// How strongly a new speed counts when the hand gets faster. A hand that slows down counts fully at once.
    /// </summary>
    public const float Smoothing = 0.5f;

    private Vector2 _last;
    private long? _lastTime;
    private Vector2 _velocity;

    /// <summary>
    /// Gets how far the prediction looks ahead.
    /// </summary>
    public TimeSpan Lead { get; } = lead;

    /// <summary>
    /// Returns the predicted position for the current frame.
    /// </summary>
    /// <param name="position">The measured position in pixels of the camera image.</param>
    /// <returns>The predicted position. Without a lead, it is the measured position.</returns>
    public Vector2 Predict(Vector2 position)
    {
        long now = time.GetTimestamp();
        if (_lastTime is not { } lastTime || Lead <= TimeSpan.Zero)
        {
            Remember(position, now, Vector2.Zero);
            return position;
        }

        double seconds = time.GetElapsedTime(lastTime, now).TotalSeconds;
        if (seconds <= 0 || seconds > 0.5)
        {
            // Without a usable time step the speed is unknown, so nothing is predicted
            Remember(position, now, Vector2.Zero);
            return position;
        }

        Vector2 current = (position - _last) / (float)seconds;
        Vector2 velocity = current.Length() < _velocity.Length()
            ? current
            : Vector2.Lerp(_velocity, current, Smoothing);
        Remember(position, now, velocity);

        Vector2 offset = velocity * (float)Lead.TotalSeconds;
        float length = offset.Length();
        return length > MaxLead ? position + offset / length * MaxLead : position + offset;
    }

    /// <summary>
    /// Forgets the movement, for example when the hand disappears.
    /// </summary>
    public void Reset()
    {
        _lastTime = null;
        _velocity = Vector2.Zero;
    }

    private void Remember(Vector2 position, long now, Vector2 velocity)
    {
        _last = position;
        _lastTime = now;
        _velocity = velocity;
    }
}
