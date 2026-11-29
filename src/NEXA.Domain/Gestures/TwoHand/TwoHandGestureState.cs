using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Timing;

namespace NEXA.Domain.Gestures.TwoHand;

/// <summary>
/// State container tracking temporal windows, fingertip touch anchors, synchronous downward motions, camera-framing viewfinder rectangles, screenshot hold durations, and media play/pause cooldowns.
/// <para>
/// <b>What it is:</b> The state machine memory model for <see cref="TwoHandGestureDetector"/>.
/// </para>
/// <para>
/// <b>What it does:</b>
/// <list type="bullet">
/// <item><description>Maintains a 3.0-second active window following a fist-grab release for window actions.</description></item>
/// <item><description>Tracks live camera-frame bounding boxes spanned by dual "L" hands.</description></item>
/// <item><description>Measures continuous double-touch hold duration (2.0s required) before triggering a screenshot.</description></item>
/// <item><description>Enforces a 2.0-second directed cooldown blocking Maximize and consecutive screenshots.</description></item>
/// <item><description>Enforces a 1.5-second cooldown for dual-palm Play/Pause media toggles.</description></item>
/// <item><description>Enforces a 750ms refractory cooldown following any executed window gesture.</description></item>
/// </list>
/// </para>
/// </summary>
public class TwoHandGestureState
{
    private static readonly TimeSpan PlayPauseCooldown = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan ScreenshotBlockDuration = TimeSpan.FromSeconds(2);

    private readonly GestureTimer _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="TwoHandGestureState"/> class.
    /// </summary>
    /// <param name="time">The source of the time.</param>
    public TwoHandGestureState(TimeProvider time)
    {
        SinceFistRelease = new GestureTimer(time);
        SinceLastTrigger = new GestureTimer(time);
        SinceLastPlayPause = new GestureTimer(time);
        ScreenshotHoldTimer = new GestureTimer(time);
        ScreenshotPose = new PoseTolerance(time);
        SinceLastScreenshot = new GestureTimer(time);
        SinceLastTouch = new GestureTimer(time);
        SinceLastFeedback = new GestureTimer(time);
        _clock = new GestureTimer(time);
        _clock.Restart();
    }

    /// <summary>
    /// The time since this state was created. It is used for the movement history.
    /// </summary>
    public TimeSpan Now => _clock.Elapsed;

    /// <summary>
    /// Duration of the allowed interaction window (3.0 seconds) following a fist-grab release for Maximize/Minimize gestures.
    /// </summary>
    public static readonly TimeSpan ActiveWindowDuration = TimeSpan.FromSeconds(3.0);

    /// <summary>
    /// Minimum cooldown duration (750 milliseconds) immediately following an executed gesture.
    /// </summary>
    public static readonly TimeSpan CooldownDuration = TimeSpan.FromMilliseconds(750);

    /// <summary>
    /// Measures the time since a held window was last released.
    /// </summary>
    public GestureTimer SinceFistRelease { get; }

    /// <summary>
    /// Measures the time since a window was last maximized or minimized.
    /// </summary>
    public GestureTimer SinceLastTrigger { get; }

    /// <summary>
    /// Indicates whether the 3.0-second post-fist interaction window is currently active.
    /// </summary>
    public bool IsWindowActive => SinceFistRelease.IsWithin(ActiveWindowDuration);

    /// <summary>
    /// Indicates whether the detector is currently within the 750ms post-action cooldown period.
    /// </summary>
    public bool InCooldown => SinceLastTrigger.IsWithin(CooldownDuration);

    /// <summary>
    /// Remaining active window duration in seconds.
    /// </summary>
    public double RemainingWindowSeconds => IsWindowActive ? (ActiveWindowDuration - SinceFistRelease.Elapsed).TotalSeconds : 0.0;

    // --- Media Play/Pause Clap Tracking ---

    /// <summary>
    /// Measures the time since the last Play/Pause trigger, for the 1.5-second cooldown and the AR animation.
    /// </summary>
    public GestureTimer SinceLastPlayPause { get; }

    /// <summary>
    /// Indicates whether media play/pause triggers are currently suppressed by cooldown.
    /// </summary>
    public bool IsMediaPlayPauseInCooldown => SinceLastPlayPause.IsWithin(PlayPauseCooldown);

    /// <summary>
    /// Number of consecutive frames that dual open palms have been touching in clap/prayer posture.
    /// </summary>
    public int ConsecutiveClapFrames { get; internal set; } = 0;

    /// <summary>
    /// 2D camera coordinates center point where the Play/Pause pulse animation originates.
    /// </summary>
    public Vector2 LastMediaFeedbackCenter { get; internal set; }

    // --- Camera Frame Screenshot Tracking ---

    /// <summary>
    /// Gets or sets a value indicating whether both hands are simultaneously forming an "L" posture.
    /// </summary>
    public bool IsCameraFrameActive { get; internal set; } = false;

    /// <summary>
    /// The live 2D camera coordinates bounding rectangle spanned by all 4 extended fingertips (Thumb 1, Index 1, Thumb 2, Index 2).
    /// </summary>
    public RectangleF LiveCameraFrameRect { get; internal set; }

    /// <summary>
    /// Measures how long the fingers have touched without interruption before a screenshot is triggered.
    /// </summary>
    public GestureTimer ScreenshotHoldTimer { get; }

    /// <summary>
    /// Ignores short interruptions while the fingers touch.
    /// </summary>
    public PoseTolerance ScreenshotPose { get; }

    /// <summary>
    /// The required double-touch hold duration in seconds (2.0s) before executing a screenshot.
    /// </summary>
    public double RequiredScreenshotHoldSeconds { get; internal set; } = 2.0;

    /// <summary>
    /// Elapsed double-touch hold duration in seconds.
    /// </summary>
    public double ScreenshotHoldDurationSeconds { get; internal set; } = 0.0;

    /// <summary>
    /// Normalized hold progress from 0.0 to 1.0.
    /// </summary>
    public double ScreenshotHoldProgress { get; internal set; } = 0.0;

    /// <summary>
    /// Measures the time since the last screenshot. Maximize and further screenshots are blocked for 2.0 seconds.
    /// </summary>
    public GestureTimer SinceLastScreenshot { get; }

    /// <summary>
    /// Indicates whether screenshot actions are currently suppressed by a recent screenshot trigger.
    /// </summary>
    public bool IsScreenshotBlocked => SinceLastScreenshot.IsWithin(ScreenshotBlockDuration);

    /// <summary>
    /// 2D camera coordinates rectangle of the most recently captured screenshot.
    /// </summary>
    public RectangleF LastCapturedFrameRect { get; internal set; }

    /// <summary>
    /// The result of the most recent screenshot.
    /// </summary>
    public ScreenshotResult LastScreenshot { get; internal set; } = ScreenshotResult.Failed;

    // --- Maximize Touch Tracking ---

    /// <summary>
    /// Gets or sets a value indicating whether both index fingertips are actively touching.
    /// </summary>
    public bool IsTouchActive { get; internal set; } = false;

    /// <summary>
    /// Number of consecutive frames the index fingertips have been touching.
    /// </summary>
    public int ConsecutiveTouchFrames { get; internal set; } = 0;

    /// <summary>
    /// Measures the time since the index fingertips last touched.
    /// </summary>
    public GestureTimer SinceLastTouch { get; }

    /// <summary>
    /// 2D coordinate of the first hand's index fingertip at the last touch.
    /// </summary>
    public Vector2 TouchPoint1 { get; internal set; }

    /// <summary>
    /// 2D coordinate of the second hand's index fingertip at the last touch.
    /// </summary>
    public Vector2 TouchPoint2 { get; internal set; }

    // --- Minimize Synchronous Downward Tracking ---

    /// <summary>
    /// Sliding window queue of dual-hand palm positions for downward velocity analysis. The times come from <see cref="Now"/>.
    /// </summary>
    public Queue<(Vector2 Hand1, Vector2 Hand2, TimeSpan Time)> DownwardHistory { get; } = new();

    // --- Visual Feedback & Telemetry ---

    /// <summary>
    /// Action label ("MAXIMIZE", "MINIMIZE", "SCREENSHOT", or "PLAY / PAUSE") of the most recently executed gesture.
    /// </summary>
    public string LastAction { get; internal set; } = string.Empty;

    /// <summary>
    /// Measures the time since the last executed action, for the floating AR animation.
    /// </summary>
    public GestureTimer SinceLastFeedback { get; }

    /// <summary>
    /// 2D center point between both hands where visual feedback animation originates.
    /// </summary>
    public Vector2 LastFeedbackCenter { get; internal set; }
}
