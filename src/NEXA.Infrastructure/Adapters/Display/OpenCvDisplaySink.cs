using NEXA.Application.Abstractions;
using OpenCvSharp;

namespace NEXA.Infrastructure.Adapters.Display;

/// <summary>
/// Shows the images in an OpenCV window. The window opens with the first image.
/// </summary>
/// <param name="windowTitle">The title of the window.</param>
public sealed class OpenCvDisplaySink(string windowTitle = "NEXA - MediaPipe Hand Tracking [ONNX]") : IDisplaySink
{
    private bool _isOpened;

    /// <inheritdoc/>
    public bool IsClosed => _isOpened && Cv2.GetWindowProperty(windowTitle, WindowPropertyFlags.Visible) < 1;

    /// <inheritdoc/>
    public void ShowImage(Mat image)
    {
        if (!_isOpened)
        {
            Cv2.NamedWindow(windowTitle, WindowFlags.AutoSize);
            _isOpened = true;
        }

        Cv2.ImShow(windowTitle, image);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        // If the user has already closed the window, OpenCV would report an error
        if (_isOpened && !IsClosed)
        {
            Cv2.DestroyWindow(windowTitle);
        }

        _isOpened = false;
    }
}
