using OpenCvSharp;

namespace NEXA.Presentation.Overlays;

/// <summary>
/// Draws the image that is shown while there are no frames.
/// </summary>
public static class WaitingScreenRenderer
{
    private static readonly Size ScreenSize = new(1280, 720);
    private static readonly Scalar Title = new(0, 220, 255);
    private static readonly Scalar Text = new(225, 225, 225);

    /// <summary>
    /// Creates the image. The caller has to dispose it.
    /// </summary>
    /// <param name="sourceName">The name of the video source.</param>
    /// <returns>The new image.</returns>
    public static Mat Create(string sourceName)
    {
        Mat image = new(ScreenSize, MatType.CV_8UC3, new Scalar(25, 25, 25));
        OverlayText.Draw(image, "Waiting for video...", new Point(100, 340), 1.4, Title, 2);
        OverlayText.Draw(image, $"Source: {sourceName}", new Point(100, 400), 0.8, Text, 2);
        return image;
    }
}
