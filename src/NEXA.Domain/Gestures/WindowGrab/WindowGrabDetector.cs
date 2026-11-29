using System;
using System.Drawing;
using System.Numerics;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Filter;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures.WindowGrab;

/// <summary>
/// Domain-level analyzer evaluating continuous fist-hold gestures, delta window repositioning, initial 50%x50% scaling, and coordinating 8-zone Snap docking.
/// <para>
/// <b>What it is:</b> The high-level coordinator detecting and managing real Windows desktop window manipulation.
/// </para>
/// <para>
/// <b>What it does:</b>
/// <list type="number">
/// <item><description><b>Hold Detection &amp; Auto-Resize:</b> Holding a fist for 2.0s over a window engages dragging and automatically resizes the window to half the width and height of the monitor, below the hand.</description></item>
/// <item><description><b>Delta Dragging:</b> Translates the window by tracking relative hand coordinate changes from the initial grab anchor.</description></item>
/// <item><description><b>Delegated Snap &amp; Motion Processing:</b> Delegates 8-zone docking to <see cref="WindowSnapEngine"/>, coordinate conversion to <see cref="ScreenCoordinateMapper"/>, and adaptive motion smoothing to <see cref="OneEuroFilter2D"/>.</description></item>
/// <item><description><b>Release Debouncing:</b> Enforces a 120ms buffer to absorb temporary tracking flutter without dropping the window.</description></item>
/// </list>
/// </para>
/// </summary>
public class WindowGrabDetector
{
    private readonly ScreenLayout _screens;
    private readonly ScreenCoordinateMapper _coordinateMapper;
    private readonly WindowSnapEngine _snapEngine;
    private readonly OneEuroFilter2D _smoother;
    private readonly GestureTimer _clock;

    /// <summary>
    /// Gets the internal state container tracking hold durations, drag deltas, and snap alignments.
    /// </summary>
    public WindowGrabState State { get; }

    /// <summary>
    /// Gets or sets a value indicating whether window grab detection is enabled.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Initializes a new instance of the <see cref="WindowGrabDetector"/> class.
    /// </summary>
    /// <param name="screens">The monitors that can be used.</param>
    /// <param name="coordinateMapper">Optional custom coordinate mapper.</param>
    /// <param name="snapEngine">Optional custom snap engine.</param>
    /// <param name="smoother">Optional custom 2D OneEuroFilter instance.</param>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    public WindowGrabDetector(
        ScreenLayout screens,
        ScreenCoordinateMapper? coordinateMapper = null,
        WindowSnapEngine? snapEngine = null,
        OneEuroFilter2D? smoother = null,
        TimeProvider? time = null)
    {
        time ??= TimeProvider.System;
        State = new WindowGrabState(time);
        _clock = new GestureTimer(time);
        _clock.Restart();

        _screens = screens;
        _coordinateMapper = coordinateMapper ?? new ScreenCoordinateMapper(screens);
        _snapEngine = snapEngine ?? new WindowSnapEngine(screens);
        _smoother = smoother ?? new OneEuroFilter2D(freq: 30, minCutoff: 1.2, beta: 0.02);
    }

    /// <summary>
    /// Evaluates hand tracking data for the current frame, updates grab/drag state, and detects edge snapping.
    /// </summary>
    /// <param name="hand">The tracked hand instance.</param>
    /// <param name="frameWidth">Camera frame width in pixels.</param>
    /// <param name="frameHeight">Camera frame height in pixels.</param>
    /// <param name="inputSink">The output adapter used to find and move windows.</param>
    /// <returns>The grabbed window and its new position, or <c>null</c> if no window is grabbed.</returns>
    public (WindowId Window, int X, int Y)? Update(
        TrackedHand? hand,
        int frameWidth,
        int frameHeight,
        IInputSink inputSink)
    {
        if (!Enabled)
        {
            Reset();
            return null;
        }

        double timestamp = _clock.Elapsed.TotalSeconds;

        if (!IsHolding(hand))
        {
            if (State.IsGrabbed)
            {
                if (!State.ReleaseTimer.IsRunning)
                {
                    State.ReleaseTimer.Restart();
                }

                if (State.ReleaseTimer.Elapsed >= WindowGrabState.ReleaseTolerance)
                {
                    Reset();
                    return null;
                }

                return GetTarget();
            }

            ResetHold();
            return null;
        }

        // Hand is actively making a fist
        State.ReleaseTimer.Reset();
        Vector2 palmCenter = hand!.SmoothedLandmarks2D[9];
        State.LastPalmCenter = palmCenter;

        (double screenX, double screenY) = _coordinateMapper.MapToScreen(palmCenter.X, palmCenter.Y, frameWidth, frameHeight);
        Point handPosition = new((int)Math.Round(screenX), (int)Math.Round(screenY));

        if (!State.IsGrabbed)
        {
            if (!State.HoldTimer.IsRunning)
            {
                State.HoldTimer.Restart();
            }

            State.HoldDurationSeconds = State.HoldTimer.Elapsed.TotalSeconds;

            if (State.HoldDurationSeconds >= State.RequiredHoldSeconds)
            {
                if (inputSink.GetWindowAt(handPosition.X, handPosition.Y) is { } window && inputSink.GetWindowInfo(window) is { } info)
                {
                    State.IsGrabbed = true;
                    State.TargetWindow = window;
                    State.CachedWindowTitle = info.Title;

                    Rectangle monitor = _screens.GetMonitorAt(handPosition);
                    State.WindowSize = new Size(monitor.Width / 2, monitor.Height / 2);
                    State.InitialWindowBounds = WindowSnapEngine.PlaceBelowHand(handPosition, State.WindowSize, monitor);

                    // Windows would still treat the window as maximized, even though it has another size
                    if (info.IsMaximized)
                    {
                        inputSink.RestoreWindow(window);
                    }

                    inputSink.SetWindowArea(window, State.InitialWindowBounds);
                    State.CurrentBounds = State.InitialWindowBounds;
                    State.InitialHandScreenX = handPosition.X;
                    State.InitialHandScreenY = handPosition.Y;
                    State.CurrentTargetX = State.InitialWindowBounds.X;
                    State.CurrentTargetY = State.InitialWindowBounds.Y;
                    State.ActiveSnap = WindowSnapType.None;

                    _smoother.Reset();
                    _smoother.Filter(new Vector2(State.CurrentTargetX, State.CurrentTargetY), timestamp);
                }
                else
                {
                    ResetHold();
                }
            }
        }
        else
        {
            // The window moves as far as the hand
            Rectangle moved = State.InitialWindowBounds;
            moved.Offset(handPosition.X - State.InitialHandScreenX, handPosition.Y - State.InitialHandScreenY);

            if (_snapEngine.Update(State, handPosition, moved) is { } undockedPosition)
            {
                // The window starts again below the hand. With the old values, it would jump back for a moment.
                moved.Location = undockedPosition;
                _smoother.Reset();
            }

            if (State.IsSnapped)
            {
                State.CurrentTargetX = State.SnapBounds.X;
                State.CurrentTargetY = State.SnapBounds.Y;
                return GetTarget();
            }

            Vector2 smoothed = _smoother.Filter(new Vector2(moved.X, moved.Y), timestamp);
            State.CurrentTargetX = (int)Math.Round(smoothed.X);
            State.CurrentTargetY = (int)Math.Round(smoothed.Y);

            return GetTarget();
        }

        return null;
    }

    private (WindowId Window, int X, int Y)? GetTarget()
    {
        return State.TargetWindow is { } window ? (window, State.CurrentTargetX, State.CurrentTargetY) : null;
    }

    // Only a fist can grab a window. It may then open a little, because a fast movement is hard to recognize.
    private bool IsHolding(TrackedHand? hand)
    {
        return hand != null &&
               (hand.Gesture == HandGesture.Fist || (State.IsGrabbed && !HandShape.Of(hand).HasExtendedFinger));
    }

    /// <summary>
    /// Resets the hold timer when the fist gesture is interrupted before grab threshold is reached.
    /// </summary>
    private void ResetHold()
    {
        State.HoldTimer.Reset();
        State.HoldDurationSeconds = 0.0;
    }

    /// <summary>
    /// Fully resets all grab, drag, smoothing, and snap docking states.
    /// </summary>
    public void Reset()
    {
        State.IsGrabbed = false;
        State.TargetWindow = null;
        State.CachedWindowTitle = string.Empty;
        State.InitialWindowBounds = new Rectangle();
        State.WindowSize = new Size();
        State.CurrentBounds = new Rectangle();
        State.SnapBounds = new Rectangle();
        State.SnapMonitor = new Rectangle();
        State.ActiveSnap = WindowSnapType.None;
        State.InitialHandScreenX = 0;
        State.InitialHandScreenY = 0;
        State.CurrentTargetX = 0;
        State.CurrentTargetY = 0;
        State.HoldTimer.Reset();
        State.HoldDurationSeconds = 0.0;
        State.ReleaseTimer.Reset();
        State.SnapLockTimer.Reset();
        _smoother.Reset();
    }

    /// <summary>
    /// Converts desktop coordinates back to camera coordinates, for example to show where the window is.
    /// </summary>
    public (float camX, float camY) MapFromScreen(int screenX, int screenY, int frameWidth, int frameHeight)
    {
        return _coordinateMapper.MapFromScreen(screenX, screenY, frameWidth, frameHeight);
    }
}
