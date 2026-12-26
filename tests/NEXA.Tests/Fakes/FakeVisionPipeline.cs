using System;
using Microsoft.Extensions.Time.Testing;
using NEXA.Application.Abstractions;
using NEXA.Domain.Tracking.Hand;
using OpenCvSharp;

namespace NEXA.Tests.Fakes;

/// <summary>
/// Replaces the recognition with simulated hands. The simulated time moves forward with every frame, as with a 30 FPS camera.
/// </summary>
/// <param name="time">The simulated clock.</param>
public sealed class FakeVisionPipeline(FakeTimeProvider time) : IVisionPipeline
{
    /// <summary>
    /// Gets or sets the function that returns the visible hands. It receives the number of the frame, starting at 1.
    /// </summary>
    public Func<int, TrackedHand[]> GetHands { get; set; } = _ => [];

    /// <summary>
    /// Gets or sets an action that receives every frame.
    /// </summary>
    public Action<Mat>? OnFrame { get; set; }

    /// <summary>Gets the number of processed frames.</summary>
    public int ProcessedFrames { get; private set; }

    /// <summary>Gets a value indicating whether the models were warmed up.</summary>
    public bool IsWarmedUp { get; private set; }

    /// <inheritdoc/>
    public bool SmoothingEnabled { get; set; } = true;

    /// <inheritdoc/>
    public VisionResult Process(Mat frame)
    {
        time.Advance(GestureSimulator.FrameTime);
        ProcessedFrames++;
        OnFrame?.Invoke(frame);

        return new VisionResult([.. GetHands(ProcessedFrames)], null);
    }

    /// <inheritdoc/>
    public void WarmUp()
    {
        IsWarmedUp = true;
    }
}
