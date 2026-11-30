using System;
using System.Numerics;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures.TwoHand;

/// <summary>
/// Domain analyzer detecting the two-hand Clap / Prayer gesture to trigger global media play/pause.
/// <para>
/// <b>What it is:</b> Spatial multi-hand proximity and velocity kinematics analyzer.
/// </para>
/// </summary>
public static class ClapPlayPauseDetector
{
    /// <summary>
    /// Evaluates tracked hands for the Clap / Prayer gesture.
    /// </summary>
    /// <param name="hand1">First tracked hand.</param>
    /// <param name="hand2">Second tracked hand.</param>
    /// <param name="state">Shared two-hand gesture state container.</param>
    /// <param name="avgPalmSize">Average palm size in pixels.</param>
    /// <returns><c>true</c> if a clap/prayer gesture was triggered; otherwise, <c>false</c>.</returns>
    public static bool Update(TrackedHand hand1, TrackedHand hand2, TwoHandGestureState state, double avgPalmSize)
    {
        Vector2 wrist1 = hand1.SmoothedLandmarks2D[0];
        Vector2 wrist2 = hand2.SmoothedLandmarks2D[0];
        Vector2 palm1 = hand1.SmoothedLandmarks2D[9];
        Vector2 palm2 = hand2.SmoothedLandmarks2D[9];

        if (HandShape.Of(hand1).IsOpen && HandShape.Of(hand2).IsOpen)
        {
            double distPalms = Vector2.Distance(palm1, palm2);
            double distWrists = Vector2.Distance(wrist1, wrist2);
            double clapThreshold = avgPalmSize * 0.50;

            if (!state.IsMediaPlayPauseInCooldown && distPalms <= clapThreshold && distWrists <= avgPalmSize * 0.70)
            {
                state.ConsecutiveClapFrames++;
                if (state.ConsecutiveClapFrames >= 2)
                {
                    state.SinceLastPlayPause.Restart();
                    state.ConsecutiveClapFrames = 0;
                    state.LastMediaFeedbackCenter = (palm1 + palm2) / 2f;
                    state.LastAction = "PLAY / PAUSE";
                    state.SinceLastFeedback.Restart();
                    state.LastFeedbackCenter = state.LastMediaFeedbackCenter;

                    return true;
                }
            }
            else
            {
                state.ConsecutiveClapFrames = 0;
            }
        }
        else
        {
            state.ConsecutiveClapFrames = 0;
        }

        return false;
    }
}
