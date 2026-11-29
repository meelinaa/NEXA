using System;
using NEXA.Domain.Tracking.Hand;
using OpenCvSharp;

namespace NEXA.Domain.Gestures.TwoHand;

/// <summary>
/// Domain analyzer detecting the two-hand Clap / Prayer gesture to trigger global media play/pause.
/// <para>
/// <b>What it is:</b> Spatial multi-hand proximity and velocity kinematics analyzer.
/// </para>
/// </summary>
public class ClapPlayPauseDetector
{
    /// <summary>
    /// Evaluates tracked hands for the Clap / Prayer gesture.
    /// </summary>
    /// <param name="hand1">First tracked hand.</param>
    /// <param name="hand2">Second tracked hand.</param>
    /// <param name="state">Shared two-hand gesture state container.</param>
    /// <param name="avgPalmSize">Average palm size in pixels.</param>
    /// <returns><c>true</c> if a clap/prayer gesture was triggered; otherwise, <c>false</c>.</returns>
    public bool Update(TrackedHand hand1, TrackedHand hand2, TwoHandGestureState state, double avgPalmSize)
    {
        Point2f wrist1 = hand1.SmoothedLandmarks2D[0];
        Point2f wrist2 = hand2.SmoothedLandmarks2D[0];
        Point2f palm1 = hand1.SmoothedLandmarks2D[9];
        Point2f palm2 = hand2.SmoothedLandmarks2D[9];

        if (HandShape.Of(hand1).IsOpen && HandShape.Of(hand2).IsOpen)
        {
            double distPalms = Math.Sqrt(Math.Pow(palm1.X - palm2.X, 2) + Math.Pow(palm1.Y - palm2.Y, 2));
            double distWrists = Math.Sqrt(Math.Pow(wrist1.X - wrist2.X, 2) + Math.Pow(wrist1.Y - wrist2.Y, 2));
            double clapThreshold = avgPalmSize * 0.50;

            if (!state.IsMediaPlayPauseInCooldown && distPalms <= clapThreshold && distWrists <= avgPalmSize * 0.70)
            {
                state.ConsecutiveClapFrames++;
                if (state.ConsecutiveClapFrames >= 2)
                {
                    state.SinceLastPlayPause.Restart();
                    state.ConsecutiveClapFrames = 0;
                    state.LastMediaFeedbackCenter = new Point2f((palm1.X + palm2.X) / 2f, (palm1.Y + palm2.Y) / 2f);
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
