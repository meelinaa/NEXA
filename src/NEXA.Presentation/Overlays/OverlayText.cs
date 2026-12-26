using NEXA.Application.Common;
using OpenCvSharp;

namespace NEXA.Presentation.Overlays;

/// <summary>
/// Draws the texts on the camera image. All texts must use this class, because OpenCV cannot draw characters like "ä"
/// or "−". Some of them even cause an error, depending on the region of Windows.
/// </summary>
internal static class OverlayText
{
    private const HersheyFonts Font = HersheyFonts.HersheySimplex;

    /// <summary>
    /// Draws a text. Characters that OpenCV cannot draw are replaced.
    /// </summary>
    /// <param name="image">The image to draw on.</param>
    /// <param name="text">The text.</param>
    /// <param name="position">The bottom-left corner of the text.</param>
    /// <param name="scale">The size of the text.</param>
    /// <param name="color">The color.</param>
    /// <param name="thickness">The thickness of the lines in pixels.</param>
    public static void Draw(Mat image, string text, Point position, double scale, Scalar color, int thickness = 1)
    {
        Cv2.PutText(image, TextSanitizer.ToSafeAscii(text), position, Font, scale, color, thickness, LineTypes.AntiAlias);
    }

    /// <summary>
    /// Calculates how much space a text needs when it is drawn with <see cref="Draw"/>.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="scale">The size of the text.</param>
    /// <param name="thickness">The thickness of the lines in pixels.</param>
    /// <returns>The size in pixels.</returns>
    public static Size GetSize(string text, double scale, int thickness = 1)
    {
        return Cv2.GetTextSize(TextSanitizer.ToSafeAscii(text), Font, scale, thickness, out _);
    }
}
