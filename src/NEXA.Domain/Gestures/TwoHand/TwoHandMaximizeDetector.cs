using System;
using NEXA.Domain.Tracking.Hand;
using OpenCvSharp;

namespace NEXA.Domain.Gestures.TwoHand;

/// <summary>
/// Domain analyzer detecting index-fingertip contact followed by rapid horizontal expansion to maximize the active focused window.
/// <para>
/// <b>What it is:</b> Dual-index touch and outward expansion gesture detector.
/// </para>
/// </summary>
public class TwoHandMaximizeDetector
{
    /// <summary>
    /// The fingertips count as touching below this share of the palm size.
    /// </summary>
    private const double TouchDistance = 0.38;

    /// <summary>
    /// How far the fingertips must move apart, as a multiple of the touch distance. Otherwise, a slight tremor
    /// at the edge of the touch distance would be enough.
    /// </summary>
    private const double SeparationFactor = 1.5;

    /// <summary>
    /// The fingertips must move apart within this time after the last touch.
    /// </summary>
    private static readonly TimeSpan MaxSeparationTime = TimeSpan.FromMilliseconds(600);

    /// <summary>
    /// Evaluates tracked hands for the window maximize gesture.
    /// </summary>
    /// <param name="hand1">First tracked hand.</param>
    /// <param name="hand2">Second tracked hand.</param>
    /// <param name="state">Shared two-hand gesture state container.</param>
    /// <param name="avgPalmSize">Average palm size in pixels.</param>
    /// <returns><c>true</c> if a maximize gesture was triggered; otherwise, <c>false</c>.</returns>
    public bool Update(TrackedHand hand1, TrackedHand hand2, TwoHandGestureState state, double avgPalmSize)
    {
        if (state.IsScreenshotBlocked)
            return false;

        Point2f index1 = hand1.SmoothedLandmarks2D[8];
        Point2f index2 = hand2.SmoothedLandmarks2D[8];

        double touchDistance = avgPalmSize * TouchDistance;

        if (index1.DistanceTo(index2) <= touchDistance)
        {
            // The time only starts when the fingertips move apart, so they can touch for any length of time.
            state.ConsecutiveTouchFrames++;
            state.IsTouchActive = state.IsTouchActive || state.ConsecutiveTouchFrames >= 2;
            state.SinceLastTouch.Restart();
            state.TouchPoint1 = index1;
            state.TouchPoint2 = index2;
            return false;
        }

        state.ConsecutiveTouchFrames = 0;

        if (!state.IsTouchActive || !state.SinceLastTouch.IsWithin(MaxSeparationTime))
        {
            ResetTouchState(state);
            return false;
        }

        if (Math.Abs(index1.X - index2.X) < touchDistance * SeparationFactor)
        {
            return false;
        }

        state.SinceLastTrigger.Restart();
        state.LastAction = "MAXIMIZE";
        state.SinceLastFeedback.Restart();
        state.LastFeedbackCenter = new Point2f((index1.X + index2.X) / 2f, (index1.Y + index2.Y) / 2f);

        ResetTouchState(state);
        return true;
    }

    /// <summary>
    /// Resets active index-touch tracking metrics.
    /// </summary>
    /// <param name="state">Shared two-hand gesture state container.</param>
    public static void ResetTouchState(TwoHandGestureState state)
    {
        state.IsTouchActive = false;
        state.ConsecutiveTouchFrames = 0;
        state.SinceLastTouch.Reset();
    }
}
