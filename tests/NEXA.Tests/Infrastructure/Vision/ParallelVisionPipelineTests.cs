using NEXA.Application.Configuration;
using NEXA.Domain.Abstractions;
using NEXA.Infrastructure.Vision;
using NEXA.Infrastructure.Vision.Face;
using NEXA.Infrastructure.Vision.Hand;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Infrastructure.Vision;

/// <summary>
/// Tests <see cref="ParallelVisionPipeline"/> with the real models.
/// </summary>
public class ParallelVisionPipelineTests
{
    [Fact]
    public void AnEmptyImage_ContainsNoHandsAndNoFace()
    {
        using HandTracker hands = new(new TrackingOptions());
        using FaceTracker face = new();
        using Mat frame = new(720, 1280, MatType.CV_8UC3, Scalar.All(50));
        ParallelVisionPipeline pipeline = new(hands, face);

        pipeline.WarmUp();
        VisionResult result = pipeline.Process(frame);

        Assert.Empty(result.Hands);
        Assert.Null(result.Face);
    }

    [Fact]
    public void Smoothing_IsPassedOnToTheHands()
    {
        using HandTracker hands = new();
        using FaceTracker face = new();
        ParallelVisionPipeline pipeline = new(hands, face) { SmoothingEnabled = false };

        Assert.False(hands.SmoothingEnabled);
        Assert.False(pipeline.SmoothingEnabled);
    }
}
