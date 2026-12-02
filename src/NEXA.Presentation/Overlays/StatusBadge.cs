using OpenCvSharp;

namespace NEXA.Presentation.Overlays;

/// <summary>
/// Shows a short status at the top right of the image, for example while recording.
/// </summary>
public static class StatusBadge
{
    private const int Margin = 12;
    private const int Padding = 8;
    private const double Scale = 0.6;

    /// <summary>
    /// Draws the status.
    /// </summary>
    /// <param name="frame">The camera image.</param>
    /// <param name="text">The text.</param>
    public static void Render(Mat frame, string text)
    {
        Size size = OverlayText.GetSize(text, Scale, 2);
        int dot = size.Height + 6;
        Rect box = new(frame.Width - Margin - size.Width - dot - 2 * Padding, Margin, size.Width + dot + 2 * Padding, size.Height + 2 * Padding);

        TranslucentBox.Fill(frame, box, Scalar.Black, 0.6);
        Point center = new(box.X + Padding + size.Height / 2, box.Y + box.Height / 2);
        Cv2.Circle(frame, center, size.Height / 2, new Scalar(60, 60, 235), -1, LineTypes.AntiAlias);
        OverlayText.Draw(frame, text, new Point(box.X + Padding + dot, box.Y + Padding + size.Height), Scale, Scalar.White, 2);
    }
}
