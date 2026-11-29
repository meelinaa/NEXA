using System;
using OpenCvSharp;

namespace NEXA.Domain.Gestures.HearNoEvil;

/// <summary>
/// State tracking model for the "Hear No Evil" hands-to-ears speaker audio mute gesture.
/// <para>
/// <b>What it is:</b> State container tracking proximity hold durations, timestamps, and cooldown periods.
/// </para>
/// </summary>
public class HearNoEvilState
{
    /// <summary>
    /// Gets or sets a value indicating whether hands are currently held in proximity to the ears.
    /// </summary>
    public bool IsInProximity { get; internal set; }

    /// <summary>
    /// Accumulated continuous duration in seconds that hands have been held at the ears.
    /// </summary>
    public double HoldDurationSeconds { get; internal set; }

    /// <summary>
    /// Required hold duration in seconds before triggering mute (2.0s confirmation hold).
    /// </summary>
    public double RequiredHoldSeconds { get; internal set; } = 2.0;

    /// <summary>
    /// Normalized hold progress ratio [0.0 to 1.0].
    /// </summary>
    public float HoldProgress => (float)Math.Clamp(HoldDurationSeconds / RequiredHoldSeconds, 0.0, 1.0);

    /// <summary>
    /// Timestamp of the last active proximity frame.
    /// </summary>
    public DateTime LastHoldTime { get; internal set; } = DateTime.MinValue;

    /// <summary>
    /// Timestamp of the last successful speaker mute toggle.
    /// </summary>
    public DateTime LastToggleTime { get; internal set; } = DateTime.MinValue;

    /// <summary>
    /// Enforced refractory cooldown duration in seconds (5.0s) between mute and unmute transitions.
    /// </summary>
    public double CooldownSeconds { get; internal set; } = 5.0;

    /// <summary>
    /// Gets a value indicating whether the detector is in refractory cooldown (5.0s) to prevent rapid toggle flickering.
    /// </summary>
    public bool InCooldown => (DateTime.Now - LastToggleTime).TotalSeconds < CooldownSeconds;

    /// <summary>
    /// Cached state indicating whether master speaker audio output is currently muted.
    /// </summary>
    public bool IsSpeakerMuted { get; internal set; }

    /// <summary>
    /// Last detected spatial coordinate of the left ear.
    /// </summary>
    public Point2f LastLeftEar { get; internal set; }

    /// <summary>
    /// Last detected spatial coordinate of the right ear.
    /// </summary>
    public Point2f LastRightEar { get; internal set; }

    /// <summary>
    /// Resets proximity timers and hold duration.
    /// </summary>
    public void Reset()
    {
        IsInProximity = false;
        HoldDurationSeconds = 0;
        LastHoldTime = DateTime.MinValue;
    }
}
