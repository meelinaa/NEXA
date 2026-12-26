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
    private const int MaxAttempts = 5;

    // A part of an image keeps the memory of the whole image. If it is not released, only the garbage collector frees
    // this memory. It rarely runs, so NEXA used up to 3 GB in a test. It would hide the problem, so it must not run here.
    [Fact]
    public void ChangingImagesAndHandSizes_DoNotNeedMoreAndMoreMemory()
    {
        using HandLandmarkEstimator estimator = new(ModelFile.FindRequired(Path.Combine("models", "handpose_estimation.onnx")));
        PalmDetectionResult small = PalmDetectionResult.FromLandmarks(FakeHandModels.CreateHand(640, 360, size: 80));
        PalmDetectionResult large = PalmDetectionResult.FromLandmarks(FakeHandModels.CreateHand(640, 360, size: 120));
        Examine(estimator, small, large, frames: 5);

        long? growth = null;
        for (int i = 0; i < MaxAttempts && growth == null; i++)
        {
            growth = MeasureGrowth(() => Examine(estimator, small, large, frames: 100));
        }

        Assert.True(growth.HasValue, "The garbage collector ran in every attempt.");
        Assert.InRange(growth.Value, long.MinValue, 100_000_000);
    }

    /// <summary>
    /// Measures how much memory an action needs.
    /// </summary>
    /// <returns>The additional memory in bytes, or <c>null</c> if the garbage collector could not be kept from running.</returns>
    private static long? MeasureGrowth(Action action)
    {
        // Images that an interrupted attempt has left could otherwise be released during this one and hide the problem
        GC.Collect();
        GC.WaitForPendingFinalizers();

        if (!GC.TryStartNoGCRegion(50_000_000))
        {
            return null;
        }

        long growth;
        bool isValid;
        try
        {
            long before = GetMemory();
            action();
            growth = GetMemory() - before;
        }
        finally
        {
            isValid = TryEndNoGCRegion();
        }

        return isValid ? growth : null;
    }

    // .NET leaves this mode as soon as the garbage collector runs, and ending it then fails. This happened in a
    // complete test run while the PC had little free memory.
    private static bool TryEndNoGCRegion()
    {
        try
        {
            GC.EndNoGCRegion();
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    // A new image for every frame is the worst case for the memory, because nothing can be reused.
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
