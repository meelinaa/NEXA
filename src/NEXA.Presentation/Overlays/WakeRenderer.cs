using NEXA.Domain.Gestures.Wake;
using OpenCvSharp;

namespace NEXA.Presentation.Overlays;

/// <summary>
/// Shows that NEXA sleeps and how far the open hand has been held to wake it.
/// </summary>
public static class WakeRenderer
{
    private const int Height = 44;
    private const string Text = "NEXA IS ASLEEP. Hold an open hand still to wake it.";

    private static readonly Scalar Color = new(235, 200, 120);

    /// <summary>
    /// Draws the state. Nothing is drawn while NEXA is awake.
    /// </summary>
    /// <param name="frame">The camera image.</param>
    /// <param name="wake">The wake detector.</param>
    public static void Render(Mat frame, WakeDetector wake)
    {
        if (wake.IsAwake)
        {
            return;
        }

        Rect banner = new(0, frame.Height - Height, frame.Width, Height);
        TranslucentBox.Fill(frame, banner, Scalar.Black, 0.6);
        Size size = OverlayText.GetSize(Text, 0.6, 2);
        OverlayText.Draw(frame, Text, new Point((frame.Width - size.Width) / 2, frame.Height - (Height - size.Height) / 2), 0.6, Color, 2);

        if (wake.HoldPosition is { } position)
        {
            Point center = position.ToPixel();
            Cv2.Circle(frame, center, 46, new Scalar(90, 90, 90), 3, LineTypes.AntiAlias);
            Cv2.Ellipse(frame, center, new Size(46, 46), -90, 0, 360 * wake.Progress, Color, 5, LineTypes.AntiAlias);
        }
    }
}
