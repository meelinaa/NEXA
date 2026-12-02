using System.ComponentModel.DataAnnotations;

namespace NEXA.Application.Configuration;

/// <summary>
/// Domain gesture recognition thresholds and timing parameters.
/// </summary>
public class GestureOptions
{
    /// <summary>
    /// Duration in milliseconds the hand must hover within radius to trigger a dwell click. Default is 850ms.
    /// </summary>
    [Range(100, 10_000)]
    public int DwellClickMilliseconds { get; set; } = 850;

    /// <summary>
    /// Maximum allowed displacement jitter in pixels during dwell countdown. Default is 28px.
    /// </summary>
    [Range(1.0, 500.0)]
    public float DwellRadiusPixels { get; set; } = 28f;

    /// <summary>
    /// Deadzone threshold percentage (+/-) for pinch-to-resize stability. Default is 0.035 (3.5%).
    /// </summary>
    [Range(0.0, 0.5)]
    public double ResizeDeadzonePercent { get; set; } = 0.035;

    /// <summary>
    /// Percentage comfort margins applied to frame boundaries for screen coordinate projection. Default is 0.15 (15%).
    /// </summary>
    [Range(0.0, 0.45)]
    public float ScreenComfortMarginPercent { get; set; } = 0.15f;

    /// <summary>
    /// Whether the pointer and held windows can use all monitors. By default, they only use the primary one, because
    /// the pointer becomes less precise the larger the desktop is.
    /// </summary>
    public bool UseAllMonitors { get; set; }

    /// <summary>
    /// Wrist tilt angle in degrees required to trigger Undo / Redo actions. Default is 42.0 degrees.
    /// </summary>
    [Range(5.0, 170.0)]
    public double UndoRotationThresholdDegrees { get; set; } = 42.0;

    /// <summary>
    /// Whether NEXA only reacts after an open hand has been held still. It is off by default, so NEXA works as before.
    /// </summary>
    public bool RequireWakeGesture { get; set; }

    /// <summary>
    /// How long the open hand must be held still to wake NEXA, in seconds. Default is 1.0 s.
    /// </summary>
    [Range(0.3, 5.0)]
    public double WakeHoldSeconds { get; set; } = 1.0;

    /// <summary>
    /// After how many seconds without a visible hand NEXA falls asleep again. Default is 30 s.
    /// </summary>
    [Range(5, 3600)]
    public int SleepAfterSeconds { get; set; } = 30;
}
