using System;
using NEXA.Domain.Timing;
using OpenCvSharp;

namespace NEXA.Domain.Gestures.ShhhMute;

/// <summary>
/// State container tracking the "Shhh" mute gesture hold timers, proximity distances, and cooldown timestamps.
/// <para>
/// <b>What it is:</b> State machine model for <see cref="ShhhMuteDetector"/>.
/// </para>
/// </summary>
/// <param name="time">The source of the time.</param>
public class ShhhMuteState(TimeProvider time)
{
    /// <summary>
    /// Indicates whether the Index finger is currently inside the mouth target zone in the correct upright posture.
    /// </summary>
    public bool IsInProximity { get; internal set; } = false;

    /// <summary>
    /// Measures how long the fingers have been held in front of the mouth without interruption.
    /// </summary>
    public GestureTimer HoldTimer { get; } = new(time);

    /// <summary>
    /// Required hold duration in seconds (2.0s confirmation hold) to toggle mute.
    /// </summary>
    public double RequiredHoldSeconds { get; internal set; } = 2.0;

    /// <summary>
    /// Current normalized hold progress from 0.0 (entered zone) to 1.0 (triggered).
    /// </summary>
    public double HoldProgress => Math.Clamp(HoldTimer.Elapsed.TotalSeconds / RequiredHoldSeconds, 0.0, 1.0);

    /// <summary>
    /// Current distance in camera pixels between Index fingertip and mouth center.
    /// </summary>
    public double CurrentDistanceToMouth { get; internal set; } = double.MaxValue;

    /// <summary>
    /// Measures the time since the last mute toggle, for the 5.0-second cooldown and the AR feedback.
    /// </summary>
    public GestureTimer SinceLastToggle { get; } = new(time);

    /// <summary>
    /// Enforced cooldown duration in seconds (5.0s).
    /// </summary>
    public double CooldownSeconds { get; internal set; } = 5.0;

    /// <summary>
    /// Indicates whether the detector is in refractory cooldown (5.0s).
    /// </summary>
    public bool InCooldown => SinceLastToggle.IsWithin(TimeSpan.FromSeconds(CooldownSeconds));

    /// <summary>
    /// Current system mute state (<c>true</c> = Muted, <c>false</c> = Unmuted).
    /// </summary>
    public bool IsMuted { get; internal set; } = false;

    /// <summary>
    /// 2D coordinates of the mouth center during the most recent frame.
    /// </summary>
    public Point2f LastMouthCenter { get; internal set; }

    /// <summary>
    /// Resets the proximity hold timer.
    /// </summary>
    public void Reset()
    {
        IsInProximity = false;
        HoldTimer.Reset();
    }
}
