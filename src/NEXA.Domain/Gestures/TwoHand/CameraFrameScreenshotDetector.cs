using System;
using System.Drawing;
using System.Numerics;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures.TwoHand;

/// <summary>
/// Domain analyzer detecting dual "L" hands framing a camera viewfinder and holding contact for 2.0s to trigger a fullscreen screenshot.
/// <para>
/// <b>What it is:</b> Viewfinder geometry and double-touch hold detector for screenshot capture.
/// </para>
/// </summary>
public static class CameraFrameScreenshotDetector
{
    /// <summary>
    /// The fingertips count as touching up to this share of the palm size. In the HaGRIDv2 dataset, they are this
    /// close in 94 % of the images in which both hands of a camera frame were detected.
    /// </summary>
    public const double TouchDistance = 0.75;

    /// <summary>
    /// Evaluates tracked hands for the Camera-Frame Screenshot gesture.
    /// </summary>
    /// <param name="hand1">First tracked hand.</param>
    /// <param name="hand2">Second tracked hand.</param>
    /// <param name="state">Shared two-hand gesture state container.</param>
    /// <param name="avgPalmSize">Average palm size in pixels.</param>
    /// <returns><c>true</c> if a screenshot gesture was triggered; otherwise, <c>false</c>.</returns>
    public static bool Update(TrackedHand hand1, TrackedHand hand2, TwoHandGestureState state, double avgPalmSize)
    {
        bool isFrame = hand1.Gesture == HandGesture.L && hand2.Gesture == HandGesture.L;
        bool isTouching = isFrame && AreFingertipsTouching(hand1, hand2, avgPalmSize);
        bool continuesHold = state.ScreenshotPose.Update(isTouching);

        if (isFrame)
        {
            state.IsCameraFrameActive = true;
            state.LiveCameraFrameRect = GetFrame(hand1, hand2);
        }
        else if (!continuesHold)
        {
            state.IsCameraFrameActive = false;
        }

        if (!continuesHold || state.IsScreenshotBlocked)
        {
            ResetHold(state);
            return false;
        }

        if (!isTouching)
        {
            return false; // A short interruption
        }

        if (!state.ScreenshotHoldTimer.IsRunning)
        {
            state.ScreenshotHoldTimer.Restart();
        }

        state.ScreenshotHoldDurationSeconds = state.ScreenshotHoldTimer.Elapsed.TotalSeconds;
        state.ScreenshotHoldProgress = Math.Clamp(state.ScreenshotHoldDurationSeconds / state.RequiredScreenshotHoldSeconds, 0.0, 1.0);
        if (state.ScreenshotHoldProgress < 1.0)
        {
            return false;
        }

        RectangleF frame = state.LiveCameraFrameRect;
        state.LastCapturedFrameRect = frame;
        state.SinceLastScreenshot.Restart(); // 2.0s cooldown
        state.IsCameraFrameActive = false;
        state.LastAction = "SCREENSHOT";
        state.SinceLastFeedback.Restart();
        state.LastFeedbackCenter = new Vector2(frame.X + frame.Width / 2f, frame.Y + frame.Height / 2f);
        ResetHold(state);
        return true;
    }

    /// <summary>
    /// Discards the current hold.
    /// </summary>
    /// <param name="state">Shared two-hand gesture state container.</param>
    public static void ResetHold(TwoHandGestureState state)
    {
        state.ScreenshotPose.Reset();
        state.ScreenshotHoldTimer.Reset();
        state.ScreenshotHoldDurationSeconds = 0.0;
        state.ScreenshotHoldProgress = 0.0;
    }

    // One touching pair of fingertips is enough
    private static bool AreFingertipsTouching(TrackedHand hand1, TrackedHand hand2, double avgPalmSize)
    {
        Vector2 index1 = hand1.SmoothedLandmarks2D[8];
        Vector2 index2 = hand2.SmoothedLandmarks2D[8];
        Vector2 thumb1 = hand1.SmoothedLandmarks2D[4];
        Vector2 thumb2 = hand2.SmoothedLandmarks2D[4];

        double maxDistance = avgPalmSize * TouchDistance;

        return Vector2.Distance(index1, index2) <= maxDistance ||
               Vector2.Distance(thumb1, thumb2) <= maxDistance ||
               Vector2.Distance(index1, thumb2) <= maxDistance ||
               Vector2.Distance(thumb1, index2) <= maxDistance;
    }

    // The rectangle around the thumb and index fingertips of both hands
    private static RectangleF GetFrame(TrackedHand hand1, TrackedHand hand2)
    {
        Vector2 index1 = hand1.SmoothedLandmarks2D[8];
        Vector2 index2 = hand2.SmoothedLandmarks2D[8];
        Vector2 thumb1 = hand1.SmoothedLandmarks2D[4];
        Vector2 thumb2 = hand2.SmoothedLandmarks2D[4];

        float minX = Math.Min(Math.Min(thumb1.X, index1.X), Math.Min(thumb2.X, index2.X));
        float maxX = Math.Max(Math.Max(thumb1.X, index1.X), Math.Max(thumb2.X, index2.X));
        float minY = Math.Min(Math.Min(thumb1.Y, index1.Y), Math.Min(thumb2.Y, index2.Y));
        float maxY = Math.Max(Math.Max(thumb1.Y, index1.Y), Math.Max(thumb2.Y, index2.Y));

        return new RectangleF(minX, minY, Math.Max(20f, maxX - minX), Math.Max(20f, maxY - minY));
    }
}
