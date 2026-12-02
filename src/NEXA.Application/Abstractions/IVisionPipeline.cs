using OpenCvSharp;

namespace NEXA.Application.Abstractions;

/// <summary>
/// Recognizes the hands and the face in a frame. The main loop only knows this interface,
/// so tests can use simulated hands instead of the real models.
/// </summary>
public interface IVisionPipeline
{
    /// <summary>
    /// Gets or sets a value indicating whether the hand landmarks are smoothed.
    /// </summary>
    bool SmoothingEnabled { get; set; }

    /// <summary>
    /// Recognizes the hands and the face. When the method returns, the frame is no longer in use.
    /// </summary>
    /// <param name="frame">The mirrored camera image (BGR).</param>
    /// <returns>The hands and the face. These objects are reused for the next frame.</returns>
    VisionResult Process(Mat frame);

    /// <summary>
    /// Gets a short text that the image shows, for example while recording. Usually there is none.
    /// </summary>
    string? Status => null;

    /// <summary>
    /// Runs every model once, so that the first real frame is not slowed down.
    /// </summary>
    void WarmUp();
}
