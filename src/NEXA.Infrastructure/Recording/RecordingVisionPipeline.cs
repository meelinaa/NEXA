using System;
using System.IO;
using NEXA.Application.Abstractions;
using OpenCvSharp;
using Serilog;

namespace NEXA.Infrastructure.Recording;

/// <summary>
/// Passes every frame to the real recognition and saves its result. NEXA works exactly as without recording.
/// </summary>
/// <param name="inner">The real recognition.</param>
/// <param name="recorder">Writes the results.</param>
/// <param name="time">The source of the time.</param>
public sealed class RecordingVisionPipeline(IVisionPipeline inner, MovementRecorder recorder, TimeProvider time) : IVisionPipeline
{
    private static readonly ILogger Logger = Log.ForContext<RecordingVisionPipeline>();

    private long? _start;
    private bool _hasFailed;

    /// <inheritdoc />
    public bool SmoothingEnabled
    {
        get => inner.SmoothingEnabled;
        set => inner.SmoothingEnabled = value;
    }

    /// <summary>
    /// Gets a short text for the image, so that nobody records by mistake.
    /// </summary>
    public string? Status => _hasFailed
        ? "RECORDING FAILED"
        : $"REC {(_start is { } start ? time.GetElapsedTime(start) : TimeSpan.Zero):mm\\:ss}";

    /// <inheritdoc />
    public VisionResult Process(Mat frame)
    {
        VisionResult result = inner.Process(frame);
        long now = time.GetTimestamp();
        _start ??= now;

        if (!_hasFailed)
        {
            try
            {
                recorder.Write(time.GetElapsedTime(_start.Value, now), frame.Width, frame.Height, result);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                // A full disk must not end NEXA. The gestures keep working, and the image shows the problem.
                _hasFailed = true;
                Logger.Error(ex, "The recording {Path} was stopped", recorder.Path);
            }
        }

        return result;
    }

    /// <inheritdoc />
    public void WarmUp()
    {
        inner.WarmUp();
    }
}
