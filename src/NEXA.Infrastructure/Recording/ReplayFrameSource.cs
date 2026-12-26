using System;
using System.Threading.Tasks;
using NEXA.Application.Abstractions;
using OpenCvSharp;

namespace NEXA.Infrastructure.Recording;

/// <summary>
/// Replaces the camera while a recording is replayed. It delivers empty images at the recorded times.
/// <para>
/// <b>Why the number is in the image:</b> The main loop always processes the newest image and can skip older ones,
/// as with a real camera. The first two rows of every image therefore contain a marker and the number of its frame,
/// so that <see cref="ReplayVisionPipeline"/> returns exactly the matching hands. Each row has a single color, so
/// the number stays the same when the main loop mirrors the image.
/// </para>
/// </summary>
/// <param name="recording">The recording.</param>
/// <param name="time">The source of the time.</param>
public sealed class ReplayFrameSource(MovementRecording recording, TimeProvider time) : IFrameSource
{
    private static readonly Vec3b Marker = new(82, 78, 88);
    private static readonly Scalar Background = new(40, 30, 25);

    private long? _start;
    private int _next;

    /// <inheritdoc />
    public string Name => $"Recording {System.IO.Path.GetFileName(recording.Path)}";

    /// <summary>
    /// Gets a value indicating whether all frames were delivered.
    /// </summary>
    public bool HasEnded => _next >= recording.Count;

    /// <summary>
    /// Reads the number of the frame from an image of a replay.
    /// </summary>
    /// <param name="image">The image.</param>
    /// <returns>The number, or <c>null</c> if the image does not come from a replay.</returns>
    internal static int? GetFrameNumber(Mat image)
    {
        if (image.Empty() || image.Type() != MatType.CV_8UC3 || image.Rows < 2)
        {
            return null;
        }

        if (image.At<Vec3b>(0, 0) != Marker || image.At<Vec3b>(0, image.Cols - 1) != Marker)
        {
            return null;
        }

        Vec3b number = image.At<Vec3b>(1, 0);
        return number.Item0 | number.Item1 << 8 | number.Item2 << 16;
    }

    /// <inheritdoc />
    public bool Open()
    {
        return !HasEnded;
    }

    /// <inheritdoc />
    public bool Read(Mat image)
    {
        if (HasEnded)
        {
            return false;
        }

        // The first frame starts the clock. Each further one waits until its time has come.
        _start ??= time.GetTimestamp();
        WaitUntil(_start.Value, recording.GetTime(_next) - recording.GetTime(0));

        (int width, int height) = recording.GetSize(_next);
        image.Create(height, width, MatType.CV_8UC3);
        image.SetTo(Background);
        using (Mat markerRow = image.Row(0))
        using (Mat numberRow = image.Row(1))
        {
            markerRow.SetTo(new Scalar(Marker.Item0, Marker.Item1, Marker.Item2));
            numberRow.SetTo(new Scalar(_next & 0xFF, (_next >> 8) & 0xFF, (_next >> 16) & 0xFF));
        }

        _next++;
        return true;
    }

    /// <inheritdoc />
    public void Dispose()
    {
    }

    private void WaitUntil(long start, TimeSpan due)
    {
        TimeSpan wait = due - time.GetElapsedTime(start);
        if (wait <= TimeSpan.Zero)
        {
            return;
        }

        // The clock can move on before the timer starts, which then ends too late. With a simulated clock that stands
        // still until this frame arrives, it would never end. The time is therefore checked again.
        Task timer = Task.Delay(wait, time);
        if (time.GetElapsedTime(start) < due)
        {
            timer.Wait();
        }
    }
}
