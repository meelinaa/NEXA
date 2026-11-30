using NEXA.Application.Common;
using OpenCvSharp;

namespace NEXA.Presentation.Overlays;

/// <summary>
/// Shows that all gestures are stopped and how to continue.
/// </summary>
public static class EmergencyStopRenderer
{
    private const int Height = 90;

    /// <summary>
    /// Draws a red banner at the top of the frame. A phone that is held upright can send images that are higher than
    /// the screen, so the bottom may not be visible.
    /// </summary>
    /// <param name="frame">The frame to draw on.</param>
    public static void Render(Mat frame)
    {
        Cv2.Rectangle(frame, new Rect(0, 0, frame.Width, Height), new Scalar(0, 0, 170), -1);
        DrawCentered(frame, "ALL GESTURES STOPPED", 40, 1.1);
        DrawCentered(frame, "Press P in this window to continue", 74, 0.7);
    }

    private static void DrawCentered(Mat frame, string text, int y, double scale)
    {
        string safeText = TextSanitizer.ToSafeAscii(text);
        Size size = Cv2.GetTextSize(safeText, HersheyFonts.HersheySimplex, scale, 2, out _);
        Cv2.PutText(frame, safeText, new Point((frame.Width - size.Width) / 2, y),
            HersheyFonts.HersheySimplex, scale, Scalar.White, 2, LineTypes.AntiAlias);
    }
}
