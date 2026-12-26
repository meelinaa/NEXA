using System;
using System.Numerics;
using NEXA.Domain.Timing;

namespace NEXA.Domain.Gestures.HearNoEvil;

/// <summary>
/// State tracking model for the "Hear No Evil" hands-to-ears speaker audio mute gesture.
/// <para>
/// <b>What it is:</b> State container tracking proximity hold durations, timestamps, and cooldown periods.
/// </para>
/// </summary>
/// <param name="time">The source of the time.</param>
public class HearNoEvilState(TimeProvider time)
{
    /// <summary>
    /// Gets or sets a value indicating whether hands are currently held in proximity to the ears.
    /// </summary>
    public bool IsInProximity { get; internal set; }

    /// <summary>
    /// Measures how long the hands have been held at the ears without interruption.
    /// </summary>
    public GestureTimer HoldTimer { get; } = new(time);

    /// <summary>
    /// Continuous duration in seconds that hands have been held at the ears.
    /// </summary>
    public double HoldDurationSeconds => HoldTimer.Elapsed.TotalSeconds;

    /// <summary>
    /// Required hold duration in seconds before triggering mute (2.0s confirmation hold).
    /// </summary>
    public double RequiredHoldSeconds { get; internal set; } = 2.0;

    /// <summary>
    /// Normalized hold progress ratio [0.0 to 1.0].
    /// </summary>
    public float HoldProgress => (float)Math.Clamp(HoldDurationSeconds / RequiredHoldSeconds, 0.0, 1.0);

    /// <summary>
    /// Measures the time since the last frame with the hands at the ears.
    /// </summary>
    public GestureTimer SinceLastProximity { get; } = new(time);

    /// <summary>
    /// Measures the time since the last speaker mute toggle.
    /// </summary>
    public GestureTimer SinceLastToggle { get; } = new(time);

    /// <summary>
    /// Measures the time since a face was last visible.
    /// </summary>
    public GestureTimer SinceLastFace { get; } = new(time);

    /// <summary>
    /// Enforced refractory cooldown duration in seconds (5.0s) between mute and unmute transitions.
    /// </summary>
    public double CooldownSeconds { get; internal set; } = 5.0;

    /// <summary>
    /// Gets a value indicating whether the detector is in refractory cooldown (5.0s) to prevent rapid toggle flickering.
    /// </summary>
    public bool InCooldown => SinceLastToggle.IsWithin(TimeSpan.FromSeconds(CooldownSeconds));

    /// <summary>
    /// Cached state indicating whether master speaker audio output is currently muted.
    /// </summary>
    public bool IsSpeakerMuted { get; internal set; }

    /// <summary>
    /// Last detected spatial coordinate of the left ear.
    /// </summary>
    public Vector2 LastLeftEar { get; internal set; }

    /// <summary>
    /// Last detected spatial coordinate of the right ear.
    /// </summary>
    public Vector2 LastRightEar { get; internal set; }

    /// <summary>
    /// Resets proximity timers and hold duration.
    /// </summary>
    public void Reset()
    {
        IsInProximity = false;
        HoldTimer.Reset();
        SinceLastProximity.Reset();
    }
}
