using System;
using OpenCvSharp;

namespace NEXA.Application.Abstractions;

/// <summary>
/// A source of video frames, such as a webcam, a network stream or a phone.
/// </summary>
public interface IFrameSource : IDisposable
{
    /// <summary>
    /// Gets the name that is shown to the user, such as "webcam 0".
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets what another device needs to connect, or <c>null</c> if no device has to connect (anymore).
    /// </summary>
    ConnectInfo? ConnectInfo => null;

    /// <summary>
    /// Opens the source. This must be called once before the first frame is read.
    /// </summary>
    /// <returns><c>true</c> if the source is ready, or <c>false</c> if it is not available.</returns>
    bool Open();

    /// <summary>
    /// Waits for the next frame. If no frame arrives, the method returns after a short time.
    /// </summary>
    /// <param name="image">Receives the frame. Its memory is reused if the size stays the same.</param>
    /// <returns><c>true</c> if there was a new frame. The same frame is never returned twice.</returns>
    bool Read(Mat image);
}
