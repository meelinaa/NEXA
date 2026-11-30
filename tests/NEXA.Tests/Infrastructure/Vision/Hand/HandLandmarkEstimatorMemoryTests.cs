using System;
using System.Diagnostics;
using System.IO;
using NEXA.Infrastructure.Vision.Detection;
using NEXA.Infrastructure.Vision.Hand;
using NEXA.Infrastructure.Vision.Onnx;
using NEXA.Tests.Fakes;
using NEXA.Tests.Infrastructure.Vision.Onnx;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Infrastructure.Vision.Hand;

/// <summary>
/// Measures the memory of the whole process, so this test must run alone.
/// </summary>
[Collection(NonParallelTests.Name)]
public class HandLandmarkEstimatorMemoryTests
{
    // A part of an image keeps the memory of the whole image. If it is not released, only the garbage collector frees
    // this memory. It rarely runs, so NEXA used up to 3 GB in a test. Here, it does not run at all.
    [Fact]
    public void ChangingImagesAndHandSizes_DoNotNeedMoreAndMoreMemory()
    {
        using HandLandmarkEstimator estimator = new(ModelFile.FindRequired(Path.Combine("models", "handpose_estimation.onnx")));
        PalmDetectionResult small = PalmDetectionResult.FromLandmarks(FakeHandModels.CreateHand(640, 360, size: 80));
        PalmDetectionResult large = PalmDetectionResult.FromLandmarks(FakeHandModels.CreateHand(640, 360, size: 120));
        Examine(estimator, small, large, frames: 5);

        Assert.True(GC.TryStartNoGCRegion(50_000_000));
        try
        {
            long before = GetMemory();
            Examine(estimator, small, large, frames: 100);

            Assert.InRange(GetMemory() - before, long.MinValue, 100_000_000);
        }
        finally
        {
            GC.EndNoGCRegion();
        }
    }

    // Like the phone camera, this uses a new image for every frame.
    private static void Examine(HandLandmarkEstimator estimator, PalmDetectionResult small, PalmDetectionResult large, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            using Mat image = new(720, 1280, MatType.CV_8UC3, Scalar.All(90));
            estimator.Estimate(image, small);
            estimator.Estimate(image, large);
        }
    }

    private static long GetMemory()
    {
        using Process process = Process.GetCurrentProcess();
        return process.PrivateMemorySize64;
    }
}
