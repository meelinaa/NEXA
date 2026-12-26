using System;
using System.Numerics;
using NEXA.Domain.Gestures.Mouse;
using NEXA.Domain.Tracking.Hand;
using NEXA.Presentation.Overlays;
using OpenCvSharp;

namespace NEXA.Presentation.Gestures.Mouse;

/// <summary>
/// Dedicated AR renderer responsible for visual feedback of mouse cursor dwell charging rings and click ripple flashes.
/// <para>
/// <b>What it is:</b> Viewport visual feedback presenter for gesture mouse pointing and dwell clicking.
/// </para>
/// </summary>
public static class MouseFeedbackRenderer
{
    private static readonly TimeSpan FeedbackDuration = TimeSpan.FromMilliseconds(400);

    /// <summary>
    /// Renders visual feedback (radial charging arc and click ripple flash) onto the camera frame.
    /// </summary>
    /// <param name="frame">The camera image frame to draw on.</param>
    /// <param name="hand">The currently tracked hand.</param>
    /// <param name="dwellState">The dwell click state container.</param>
    /// <param name="lastClickPosition">The camera coordinate of the most recent click.</param>
    public static void Render(
        Mat frame,
        TrackedHand? hand,
        DwellClickState dwellState,
        Vector2 lastClickPosition)
    {
        if (hand == null)
        {
            return;
        }

        Point pt = hand.SmoothedLandmarks2D[8].ToPixel();

        // 1. Dwell-Click Radial Charge Ring
        if (dwellState.IsHovering && dwellState.HoverProgress > 0.05)
        {
            int radius = 22;
            int angle = (int)(dwellState.HoverProgress * 360);

            Cv2.Circle(frame, pt, radius, new Scalar(60, 60, 80), 2, LineTypes.AntiAlias);

            Scalar arcColor = dwellState.HoverProgress > 0.7
                ? new Scalar(0, 255, 120) // Green
                : new Scalar(0, 220, 255); // Cyan

            Cv2.Ellipse(frame, pt, new Size(radius, radius), -90, 0, angle, arcColor, 3, LineTypes.AntiAlias);
            Cv2.Circle(frame, pt, 4, arcColor, -1, LineTypes.AntiAlias);

            string pct = $"{(int)(dwellState.HoverProgress * 100)}%";
            OverlayText.Draw(frame, pct, new Point(pt.X + 26, pt.Y + 5), 0.40, arcColor);
        }

        // 2. Click Animation (Expanding ripple flash on dispatch)
        if (dwellState.SinceLastClick.TryGetProgress(FeedbackDuration, out float rippleProgress))
        {
            int rippleRadius = (int)(12 + rippleProgress * 40);
            Point clickPt = lastClickPosition.ToPixel();

            Cv2.Circle(frame, clickPt, rippleRadius, new Scalar(0, 255, 255), 2, LineTypes.AntiAlias);
            OverlayText.Draw(frame, "* CLICK *", new Point(clickPt.X - 28, clickPt.Y - rippleRadius - 6),
                0.52, new Scalar(0, 255, 255));
        }
    }

    /// <summary>
    /// Draws the feedback of the pinch buttons: a ring while the pinch is held, a filled dot while dragging and the
    /// name of the last click.
    /// </summary>
    /// <param name="frame">The camera image frame to draw on.</param>
    /// <param name="buttons">The pinch buttons.</param>
    public static void RenderButtons(Mat frame, PinchButtonDetector buttons)
    {
        Point point = buttons.PinchPoint.ToPixel();
        Scalar color = new(255, 180, 60);

        if (buttons.IsDragging)
        {
            Cv2.Circle(frame, point, 14, color, -1, LineTypes.AntiAlias);
            OverlayText.Draw(frame, "DRAG", new Point(point.X + 20, point.Y + 5), 0.5, color);
        }
        else if (buttons.DragProgress > 0f)
        {
            Cv2.Ellipse(frame, point, new Size(18, 18), -90, 0, 360 * buttons.DragProgress, color, 3, LineTypes.AntiAlias);
        }

        string? text = buttons.LastAction switch
        {
            MouseButtonAction.Click => "CLICK",
            MouseButtonAction.DoubleClick => "DOUBLE CLICK",
            MouseButtonAction.RightClick => "RIGHT CLICK",
            MouseButtonAction.Release => "DROP",
            _ => null
        };

        if (text != null && buttons.SinceLastAction.TryGetProgress(FeedbackDuration, out float progress))
        {
            int radius = (int)(10 + progress * 30);
            Cv2.Circle(frame, point, radius, color, 2, LineTypes.AntiAlias);
            OverlayText.Draw(frame, text, new Point(point.X - 30, point.Y - radius - 8), 0.52, color);
        }
    }
}
