using OpenCvSharp;

namespace NEXA.Presentation.Overlays;

/// <summary>
/// Draws semi-transparent boxes, for example as a background for texts.
/// </summary>
public static class TranslucentBox
{
    /// <summary>
    /// Blends a color into a part of the frame. Only this part is copied and changed, so small boxes are fast.
    /// </summary>
    /// <param name="frame">The image to draw on.</param>
    /// <param name="area">The area to fill. Parts outside of the image are ignored.</param>
    /// <param name="color">The color.</param>
    /// <param name="opacity">How strong the color is: 0 is invisible, and 1 covers the image completely.</param>
    public static void Fill(Mat frame, Rect area, Scalar color, double opacity)
    {
        Rect visible = area.Intersect(new Rect(0, 0, frame.Width, frame.Height));
        if (visible.Width <= 0 || visible.Height <= 0)
        {
            return;
        }

        using Mat region = new(frame, visible);
        using Mat box = new(visible.Size, frame.Type(), color);
        Cv2.AddWeighted(box, opacity, region, 1.0 - opacity, 0, region);
    }
}
