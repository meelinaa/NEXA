using System.Numerics;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures.Scroll;

/// <summary>
/// Domain-level gesture analyzer for vertical palm swipe detection and physics momentum scrolling.
/// <para>
/// <b>What it is:</b> A pure computational detector that converts vertical hand motions into discrete and continuous scroll commands.
/// </para>
/// <para>
/// <b>What it does:</b>
/// <list type="number">
/// <item><description><b>Activation Gating:</b> Requires an active 3.0s window following mouse pointing or a previous swipe to prevent accidental triggers.</description></item>
/// <item><description><b>Least-Squares Linear Regression:</b> Computes the trend over all points in a 250ms history window to determine speed and direction robustly.</description></item>
/// <item><description><b>Consistency Validation:</b> Enforces agreement between regression slope sign and total net displacement to filter noisy directional reversals.</description></item>
/// <item><description><b>Rest State Protection:</b> Locks opposite-direction triggering until the hand comes to a physical rest below <see cref="SwipeState.RestSpeedThreshold"/>.</description></item>
/// <item><description><b>Physics Inertia Decay:</b> Gradually expels accumulated velocity across frames to produce natural touchpad-style smooth scrolling.</description></item>
/// </list>
/// </para>
/// <para>
/// <b>Why it is used:</b> Isolates mathematical gesture recognition from Win32 interop, allowing testable and deterministic scrolling behavior.
/// </para>
/// <para>
/// <b>Consequence:</b> Generates <see cref="ScrollDecision"/> objects whenever whole <see cref="WheelDelta"/> units are ready to be dispatched.
/// </para>
/// </summary>
public class ScrollDetector
{
    /// <summary>
    /// Standard Windows mouse wheel detent increment value (120 units per scroll notch).
    /// </summary>
    public const int WheelDelta = 120;

    private readonly GestureTimer _clock;
    private readonly GestureTimer _sincePointerActive;
    private readonly GestureTimer _sinceOpenHand;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScrollDetector"/> class.
    /// </summary>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    public ScrollDetector(TimeProvider? time = null)
    {
        time ??= TimeProvider.System;
        State = new SwipeState(time);
        _sincePointerActive = new GestureTimer(time);
        _sinceOpenHand = new GestureTimer(time);
        _clock = new GestureTimer(time);
        _clock.Restart();
    }

    /// <summary>
    /// State machine tracking temporal history, recoil cooldowns, and momentum velocity.
    /// </summary>
    public SwipeState State { get; }

    /// <summary>
    /// Gets or sets a value indicating whether scroll detection is active.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Allowed time window (3.0 seconds) after pointing or swiping during which scroll gestures remain enabled.
    /// </summary>
    public static readonly TimeSpan ScrollWindowDuration = TimeSpan.FromSeconds(3.0);

    /// <summary>
    /// Counter tracking consecutive frames with invalid gestures to debounce temporary tracking dropouts caused by motion blur.
    /// </summary>
    private int _invalidGestureFrameCount;

    /// <summary>
    /// Number of consecutive dropped frames allowed before clearing swipe history.
    /// </summary>
    private const int InvalidGestureTolerance = 3;

    /// <summary>
    /// The direction of the most recent swipe, or <c>null</c> if there was none.
    /// </summary>
    public ScrollDirection? LastSwipeDirection { get; private set; }

    /// <summary>
    /// 2D image coordinates of the palm center when the swipe was initiated.
    /// </summary>
    public Vector2 LastSwipePoint { get; private set; }

    /// <summary>
    /// Initial impulse velocity magnitude assigned to the momentum accumulator.
    /// </summary>
    public double LastInitialVelocity { get; private set; }

    /// <summary>
    /// Indicates whether the 3-second activation window is currently open based on recent pointer or swipe activity.
    /// </summary>
    public bool IsWindowActive =>
        _sincePointerActive.IsWithin(ScrollWindowDuration) || State.SinceLastSwipe.IsWithin(ScrollWindowDuration);

    /// <summary>
    /// The remaining duration (in seconds) before the 3-second activation window expires.
    /// </summary>
    public double RemainingWindowSeconds =>
        Math.Max(GetRemainingSeconds(_sincePointerActive), GetRemainingSeconds(State.SinceLastSwipe));

    /// <summary>
    /// Opens the 3-second activation window. Must be called while the mouse pointer is active.
    /// </summary>
    public void NotifyPointerActive()
    {
        _sincePointerActive.Restart();
    }

    /// <summary>
    /// Discards the current swipe and stops the momentum. Otherwise, scrolling would continue later without a hand.
    /// </summary>
    public void Suspend()
    {
        ResetSwipe();
        State.MomentumVelocity = 0.0;
        State.AccumulatedDelta = 0.0;
        _invalidGestureFrameCount = 0;
        _sinceOpenHand.Reset();
    }

    /// <summary>
    /// Computes the linear regression slope (Least Squares method) across all timestamped vertical positions in the history queue.
    /// Formula: <c>slope = (N*sum(t*y) - sum(t)*sum(y)) / (N*sum(t^2) - (sum(t))^2)</c>.
    /// </summary>
    /// <param name="history">The queue of historical (Y, Time) measurements.</param>
    /// <param name="referenceTime">Reference time to compute relative delta milliseconds.</param>
    /// <returns>The slope in pixels per millisecond (negative = upward motion, positive = downward motion).</returns>
    public static double CalculateTrendSlope(Queue<(double Y, TimeSpan Time)> history, TimeSpan referenceTime)
    {
        int n = history.Count;
        if (n < 2) return 0.0;

        double sumT = 0.0;
        double sumY = 0.0;
        double sumTY = 0.0;
        double sumTT = 0.0;

        foreach ((double Y, TimeSpan Time) item in history)
        {
            double t = (item.Time - referenceTime).TotalMilliseconds;
            double y = item.Y;

            sumT += t;
            sumY += y;
            sumTY += t * y;
            sumTT += t * t;
        }

        double denominator = (n * sumTT) - (sumT * sumT);
        if (Math.Abs(denominator) < 1e-6) return 0.0;

        return ((n * sumTY) - (sumT * sumY)) / denominator;
    }

    /// <summary>
    /// Updates physical momentum inertia, decays velocity over time, and returns a <see cref="ScrollDecision"/> if whole notch units are ready.
    /// </summary>
    /// <returns>A <see cref="ScrollDecision"/> with accumulated whole wheel deltas, or <c>null</c> if no scroll is ready.</returns>
    public ScrollDecision? UpdateMomentum()
    {
        if (!Enabled || Math.Abs(State.MomentumVelocity) < SwipeState.MinMomentumVelocity)
        {
            State.MomentumVelocity = 0.0;
            State.AccumulatedDelta = 0.0;
            return null;
        }

        double dt = State.SinceMomentumUpdate.IsRunning
            ? State.SinceMomentumUpdate.Elapsed.TotalMilliseconds
            : 16.0;
        State.SinceMomentumUpdate.Restart();

        // Normalize delta time relative to standard 60 FPS tick (16ms)
        double normalizedTicks = Math.Clamp(dt / 16.0, 0.1, 4.0);
        State.AccumulatedDelta += State.MomentumVelocity * normalizedTicks;

        // Extract integer multiples of standard WHEEL_DELTA (120)
        int wholeUnits = (int)(State.AccumulatedDelta / WheelDelta) * WheelDelta;
        ScrollDecision? decision = null;

        if (wholeUnits != 0)
        {
            decision = new ScrollDecision(wholeUnits);
            State.AccumulatedDelta -= wholeUnits;
        }

        // Apply exponential velocity decay (friction)
        State.MomentumVelocity *= Math.Pow(SwipeState.MomentumDecay, normalizedTicks);
        return decision;
    }

    /// <summary>
    /// Evaluates hand motion in the current frame to detect new swipe gestures and initiate momentum impulses.
    /// </summary>
    /// <param name="hand">The tracked hand instance with smoothed landmarks.</param>
    /// <returns>A <see cref="ScrollDecision"/> if an immediate discrete scroll is triggered, or <c>null</c>.</returns>
    public ScrollDecision? Update(TrackedHand? hand)
    {
        if (!Enabled || hand == null)
        {
            CountInvalidFrame();
            return null;
        }

        // Check 3-second activation window
        if (!IsWindowActive)
        {
            ResetSwipe();
            _invalidGestureFrameCount = 0;
            return null;
        }

        // A fast hand is blurry and is often not recognized as open (Other). But if no open hand was visible a moment
        // ago, this is probably a relaxed hand that is not supposed to scroll.
        if (hand.Gesture is HandGesture.HandUp or HandGesture.HandDown or HandGesture.OpenPalm)
        {
            _sinceOpenHand.Restart();
        }
        else if (hand.Gesture != HandGesture.Other || !_sinceOpenHand.IsWithin(SwipeState.WindowSize))
        {
            CountInvalidFrame();
            return null;
        }

        _invalidGestureFrameCount = 0;

        Vector2 palmCenter = hand.SmoothedLandmarks2D[9];
        TimeSpan now = _clock.Elapsed;

        State.History.Enqueue((palmCenter.Y, now));

        // Purge historical samples older than 250ms
        while (State.History.Count > 0 && now - State.History.Peek().Time > SwipeState.WindowSize)
        {
            State.History.Dequeue();
        }

        // Require minimum sample count for stable regression
        if (State.History.Count < 4) return null;

        // Compute the velocity and the distance. They are relative to the size of the hand.
        double palmSize = Math.Max(1.0, hand.PalmSize);
        double velocity = CalculateTrendSlope(State.History, now) * 1000.0 / palmSize;
        double speed = Math.Abs(velocity);
        State.LastVelocity = velocity;

        double totalDisplacement = (palmCenter.Y - State.History.Peek().Y) / palmSize;

        // Rest phase enforcement after a prior swipe
        if (State.WaitingForRest)
        {
            if (!State.InCooldown && speed < SwipeState.RestSpeedThreshold)
            {
                State.WaitingForRest = false;
            }
            return null;
        }

        // Swipe evaluation: Check distance and speed thresholds
        if (Math.Abs(totalDisplacement) > SwipeState.MinDistance && speed > SwipeState.MinSpeed)
        {
            // Consistency check: Velocity and total displacement must agree in sign
            bool isMovingUp = velocity < 0;
            if (isMovingUp != totalDisplacement < 0)
            {
                return null;
            }

            double speedNormalized = Math.Clamp((speed - SwipeState.MinSpeed) / SwipeState.SpeedRange, 0.0, 1.0);
            double initialVelocity = 45.0 + speedNormalized * 115.0;
            LastInitialVelocity = initialVelocity;

            // Directional mapping: Hand moving up (decreasing Y) -> Scroll DOWN; Hand moving down -> Scroll UP
            double newVelocity = isMovingUp ? -initialVelocity : initialVelocity;

            // Chained swipe momentum compounding
            if (Math.Sign(newVelocity) == Math.Sign(State.MomentumVelocity))
            {
                State.MomentumVelocity = Math.Clamp(State.MomentumVelocity + newVelocity * 0.75, -240.0, 240.0);
            }
            else
            {
                State.MomentumVelocity = newVelocity;
            }

            LastSwipeDirection = isMovingUp ? ScrollDirection.Down : ScrollDirection.Up;
            LastSwipePoint = palmCenter;
            State.SinceLastSwipe.Restart();
            State.SinceMomentumUpdate.Restart();
            State.History.Clear();
            State.WaitingForRest = true;
        }

        return null;
    }

    private void CountInvalidFrame()
    {
        _invalidGestureFrameCount++;
        if (_invalidGestureFrameCount >= InvalidGestureTolerance)
        {
            ResetSwipe();
        }
    }

    private void ResetSwipe()
    {
        State.History.Clear();
        State.WaitingForRest = false;
    }

    private static double GetRemainingSeconds(GestureTimer timer)
    {
        return timer.IsWithin(ScrollWindowDuration) ? (ScrollWindowDuration - timer.Elapsed).TotalSeconds : 0.0;
    }
}
