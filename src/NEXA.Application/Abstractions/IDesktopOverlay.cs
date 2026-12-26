using OpenCvSharp;

namespace NEXA.Application.Abstractions;

/// <summary>
/// Shows an image directly on the desktop, above all windows. Clicks go through it to the program below.
/// </summary>
public interface IDesktopOverlay
{
    /// <summary>
    /// Shows the image at the given screen position, or hides the overlay.
    /// </summary>
    /// <param name="image">An image with four channels (blue, green, red, opacity), whose colors are already
    /// multiplied with the opacity. <c>null</c> hides the overlay.</param>
    /// <param name="left">The screen position of the left edge.</param>
    /// <param name="top">The screen position of the top edge.</param>
    void Show(Mat? image, int left, int top);
}
