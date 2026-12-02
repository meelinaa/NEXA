using System;
using NEXA.Application.Abstractions;
using OpenCvSharp;

namespace NEXA.Infrastructure.Recording;

/// <summary>
/// Replaces the recognition while a recording is replayed. It returns the recorded hands and face of each image, so
/// that everything after the recognition works as in the app. No model is loaded.
/// </summary>
/// <param name="recording">The recording.</param>
public sealed class ReplayVisionPipeline(MovementRecording recording) : IVisionPipeline
{
    private int _last = -1;

    /// <summary>
    /// Gets or sets a value that has no effect, because the recording already contains smoothed landmarks.
    /// </summary>
    public bool SmoothingEnabled { get; set; } = true;

    /// <summary>
    /// Gets a short text for the image, so that a replay is not mistaken for the camera.
    /// </summary>
    public string? Status => _last + 1 >= recording.Count
        ? "REPLAY FINISHED"
        : $"REPLAY {(_last < 0 ? TimeSpan.Zero : recording.GetTime(_last)):mm\\:ss} / {recording.Duration:mm\\:ss}";

    /// <inheritdoc />
    public VisionResult Process(Mat frame)
    {
        if (ReplayFrameSource.GetFrameNumber(frame) is not { } number || number < 0 || number >= recording.Count)
        {
            return new VisionResult([], null);
        }

        _last = number;
        return recording.GetResult(number);
    }

    /// <inheritdoc />
    public void WarmUp()
    {
    }
}
