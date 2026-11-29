using System;
using System.Numerics;
using NEXA.Domain.Timing;

namespace NEXA.Domain.Gestures.Mouse;

/// <summary>
/// State container tracking the progress, anchor location, and cooldown of dwell-click hover interactions.
/// <para>
/// <b>What it is:</b> The state model for hands-free mouse clicking via stationary hovering.
/// </para>
/// <para>
/// <b>What it does:</b>
/// <list type="bullet">
/// <item><description>Maintains an anchor screen coordinate when the user begins hovering in one place.</description></item>
/// <item><description>Measures continuous hover duration within a tolerance radius (<see cref="DwellRadiusPx"/>) using a high-precision stopwatch.</description></item>
/// <item><description>Enforces a 500ms post-click cooldown and waits until the pointer has moved away before the next click.</description></item>
/// </list>
/// </para>
/// <para>
/// <b>Why it is used:</b> Enables users to click UI buttons and desktop icons simply by holding their index fingertip steady without needing to pinch or switch gestures.
/// </para>
/// <para>
/// <b>Consequence:</b> Provides a predictable, fatigue-free clicking mechanism.
/// </para>
/// </summary>
/// <param name="time">The source of the time.</param>
public class DwellClickState(TimeProvider time)
{
    private static readonly TimeSpan Cooldown = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// Gets or sets a value indicating whether the user's fingertip is actively hovering inside the dwell anchor radius.
    /// </summary>
    public bool IsHovering { get; internal set; } = false;

    /// <summary>
    /// The normalized hover completion progress from 0.0 (started) to 1.0 (click triggered).
    /// Used directly to render the radial charging progress ring.
    /// </summary>
    public double HoverProgress { get; internal set; } = 0.0;

    /// <summary>
    /// The maximum allowable drift radius in screen pixels (28.0 px) around the anchor point before the hover timer resets.
    /// </summary>
    public double DwellRadiusPx { get; internal set; } = 28.0;

    /// <summary>
    /// The required stationary dwell duration in seconds (0.85s) before triggering a left mouse click.
    /// </summary>
    public double RequiredDwellSeconds { get; internal set; } = 0.85;

    /// <summary>
    /// The stationary screen coordinate anchor point where the current dwell cycle started.
    /// </summary>
    public Vector2 AnchorScreenPos { get; internal set; }

    /// <summary>
    /// Measures how long the pointer has stayed at the current anchor point.
    /// </summary>
    public GestureTimer DwellTimer { get; } = new(time);

    /// <summary>
    /// Measures the time since the most recent click.
    /// </summary>
    public GestureTimer SinceLastClick { get; } = new(time);

    /// <summary>
    /// Indicates whether the clicker is currently in a 500ms post-click cooldown refractory period.
    /// </summary>
    public bool InCooldown => SinceLastClick.IsWithin(Cooldown);

    /// <summary>
    /// Indicates whether the pointer has not left the position of the last click yet. Until then, a resting hand
    /// does not click again.
    /// </summary>
    public bool WaitingForMovement { get; internal set; }

    /// <summary>
    /// Resets hover timers and progress state. The position of the last click is kept.
    /// </summary>
    public void Reset()
    {
        IsHovering = false;
        HoverProgress = 0.0;
        DwellTimer.Reset();
    }
}
