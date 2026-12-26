using System.Numerics;
using NEXA.Application.Abstractions;
using NEXA.Application.Configuration;
using NEXA.Domain.Tracking.Face;
using NEXA.Infrastructure.Vision;
using NEXA.Infrastructure.Vision.Face;
using NEXA.Infrastructure.Vision.Hand;
using NEXA.Tests.Fakes;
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

    // Checks that the face is recognized at the same time as the hands, and that its position and confidence are correct.
    [Fact]
    public void AFace_IsFoundWithItsMouthAndEars()
    {
        using HandTracker hands = new(new TrackingOptions());
        using FaceTracker faceTracker = new();
        using Mat frame = DrawnFace.Create();
        ParallelVisionPipeline pipeline = new(hands, faceTracker);

        VisionResult result = pipeline.Process(frame);

        TrackedFace face = Assert.IsType<TrackedFace>(result.Face);
        Assert.Empty(result.Hands);
        Assert.InRange(face.Confidence, 0.9f, 1.0f); // Was above 10 before, so more than 1000 %
        Assert.True(Vector2.Distance(face.MouthCenter, DrawnFace.Mouth) < 15, $"The mouth was found at {face.MouthCenter}.");
        Assert.InRange(face.RightEar.X, DrawnFace.Ears.Left - 25, DrawnFace.Ears.Left + 25);
        Assert.InRange(face.LeftEar.X, DrawnFace.Ears.Right - 25, DrawnFace.Ears.Right + 25);
    }

    // Scaled down, one side of these images used to be 0 pixels long. The error ended NEXA.
    [Theory]
    [InlineData(1920, 4)]
    [InlineData(4, 1920)]
    [InlineData(1, 1)]
    public void ExtremelySmallAndNarrowImages_CauseNoError(int width, int height)
    {
        using HandTracker hands = new(new TrackingOptions());
        using FaceTracker face = new();
        using Mat frame = new(height, width, MatType.CV_8UC3, Scalar.All(90));
        ParallelVisionPipeline pipeline = new(hands, face);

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
