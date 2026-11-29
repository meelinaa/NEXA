using NEXA.Domain.Abstractions;
using OpenCvSharp;

namespace NEXA.Infrastructure.Adapters.Display;

/// <summary>
/// Concrete OpenCV implementation of <see cref="IKeyboardEventSource"/> wrapping <see cref="Cv2.WaitKey(int)"/>.
/// </summary>
public class OpenCvKeyboardEventSource : IKeyboardEventSource
{
    /// <inheritdoc/>
    public int WaitKey(int delayMs)
    {
        return Cv2.WaitKey(delayMs);
    }
}
