using System;
using System.Drawing;
using System.Numerics;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Timing;

namespace NEXA.Domain.Gestures.WindowGrab;

/// <summary>
/// State model for real OS window grabbing, hold tracking, delta dragging, and edge snap docking.
/// <para>
/// <b>What it is:</b> The state machine memory model for <see cref="WindowGrabDetector"/>.
/// </para>
/// <para>
/// <b>What it does:</b>
/// <list type="bullet">
/// <item><description>Tracks continuous fist hold duration toward the 2.0s engagement threshold.</description></item>
/// <item><description>Holds the grabbed window, its title, and its initial desktop bounds.</description></item>
/// <item><description>Maintains initial and current hand screen coordinates for delta translation calculations.</description></item>
/// <item><description>Tracks edge docking state (Snap Left, Snap Right, Snap Top), lock timer (300ms), and the window size to restore.</description></item>
/// <item><description>Provides a 120ms time-based release debounce to prevent accidental dropouts during camera tracking flutter.</description></item>
/// </list>
/// </para>
/// <para>
/// <b>Why it is used:</b> Encapsulates window manipulation state cleanly in the Domain layer.
/// </para>
/// <para>
/// <b>Consequence:</b> Provides stable, jitter-free multi-frame window dragging and docking.
/// </para>
/// </summary>
/// <param name="time">The source of the time.</param>
public class WindowGrabState(TimeProvider time)
{
    /// <summary>
    /// Gets or sets a value indicating whether a desktop window is actively grabbed and following hand motion.
    /// </summary>
    public bool IsGrabbed { get; internal set; } = false;

    /// <summary>
    /// Duration in seconds that the fist gesture has been continuously maintained.
    /// </summary>
    public double HoldDurationSeconds { get; internal set; } = 0.0;

    /// <summary>
    /// Required continuous hold duration in seconds (2.0s) before grab engagement activates.
    /// </summary>
    public double RequiredHoldSeconds { get; internal set; } = 2.0;

    /// <summary>
    /// The grabbed window, or <c>null</c> if there is none.
    /// </summary>
    public WindowId? TargetWindow { get; internal set; }

    /// <summary>
    /// The cached title text of the grabbed window, queried strictly once on grab start.
    /// </summary>
    public string CachedWindowTitle { get; internal set; } = string.Empty;

    /// <summary>
    /// The initial desktop rectangle (X, Y, Width, Height) of the window when the grab engaged.
    /// </summary>
    public Rectangle InitialWindowBounds { get; internal set; }

    /// <summary>
    /// The current size of the undocked window. Resizing changes it, but <see cref="InitialWindowBounds"/> stays the same.
    /// </summary>
    public Size WindowSize { get; internal set; }

    /// <summary>
    /// The position and size the window currently has on the desktop, including docking and resizing.
    /// </summary>
    public Rectangle CurrentBounds { get; internal set; }

    /// <summary>
    /// The initial horizontal desktop screen coordinate of the hand when the grab engaged.
    /// </summary>
    public int InitialHandScreenX { get; internal set; }

    /// <summary>
    /// The initial vertical desktop screen coordinate of the hand when the grab engaged.
    /// </summary>
    public int InitialHandScreenY { get; internal set; }

    /// <summary>
    /// The smoothed desktop X coordinate for the window in its initial size.
    /// </summary>
    public int CurrentTargetX { get; internal set; }

    /// <summary>
    /// The smoothed desktop Y coordinate for the window in its initial size.
    /// </summary>
    public int CurrentTargetY { get; internal set; }

    /// <summary>
    /// The current edge snap docking alignment of the grabbed window.
    /// </summary>
    public WindowSnapType ActiveSnap { get; internal set; } = WindowSnapType.None;

    /// <summary>
    /// Indicates whether the window is currently docked to an edge.
    /// </summary>
    public bool IsSnapped => ActiveSnap != WindowSnapType.None;

    /// <summary>
    /// The area of the monitor to which the window is docked.
    /// </summary>
    public Rectangle SnapMonitor { get; internal set; }

    /// <summary>
    /// The computed desktop boundary rectangle applied during the active snap state.
    /// </summary>
    public Rectangle SnapBounds { get; internal set; }

    /// <summary>
    /// Most recent 2D palm center position recorded during tracking.
    /// </summary>
    public Vector2 LastPalmCenter { get; internal set; }

    /// <summary>
    /// Measures how long the fist has been held without interruption.
    /// </summary>
    public GestureTimer HoldTimer { get; } = new(time);

    /// <summary>
    /// Measures the time since the fist was last visible, for the release tolerance.
    /// </summary>
    public GestureTimer ReleaseTimer { get; } = new(time);

    /// <summary>
    /// Measures the time since the window was docked, for the 300ms latch lock.
    /// </summary>
    public GestureTimer SnapLockTimer { get; } = new(time);

    /// <summary>
    /// Minimum duration (300ms) that a window remains firmly locked in snap dock before un-dock pull away is evaluated.
    /// </summary>
    public static readonly TimeSpan SnapLockDuration = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// Time-based tolerance (120ms) before confirming gesture release.
    /// </summary>
    public static readonly TimeSpan ReleaseTolerance = TimeSpan.FromMilliseconds(120);
}
