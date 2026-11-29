using NEXA.Application.Common;
using OpenCvSharp;

namespace NEXA.Presentation.Overlays;

/// <summary>
/// Draws the image that is shown while there are no frames.
/// </summary>
public sealed class WaitingScreenRenderer
{
    private static readonly Size ScreenSize = new(1280, 720);

    /// <summary>
    /// Creates the image. The caller has to dispose it.
    /// </summary>
    /// <param name="sourceName">The name of the video source.</param>
    /// <returns>The new image.</returns>
    public Mat Create(string sourceName)
    {
        Mat image = new(ScreenSize, MatType.CV_8UC3, new Scalar(25, 25, 25));

        DrawText(image, "Waiting for video...", 340, 1.4, new Scalar(0, 220, 255));
        DrawText(image, $"Source: {sourceName}", 400, 0.8, new Scalar(190, 190, 190));

        return image;
    }

    private static void DrawText(Mat image, string text, int y, double scale, Scalar color)
    {
        Cv2.PutText(image, TextSanitizer.ToSafeAscii(text), new Point(100, y),
            HersheyFonts.HersheySimplex, scale, color, 2, LineTypes.AntiAlias);
    }
}
