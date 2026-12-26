using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.ML.OnnxRuntime;
using NEXA.Infrastructure.Vision.Detection;
using NEXA.Infrastructure.Vision.Face;
using NEXA.Infrastructure.Vision.Hand;
using NEXA.Infrastructure.Vision.Onnx;
using NEXA.Tests.Fakes;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Infrastructure.Vision.Onnx;

/// <summary>
/// Tests for <see cref="OnnxModel"/> and the four classes that use it. They run the real models on the CPU.
/// </summary>
public class OnnxModelTests
{
    // Before the fix, writing a single value allocated an array. That added up to more than 1 MB per run.
    private const long MaxBytesPerRun = 64 * 1024;

    [Fact]
    public void Run_UsesTheInputBuffer()
    {
        using OnnxModel model = new(FindModel("blazeface.onnx"), "input", [1, 3, 128, 128]);

        model.InputBuffer.Clear();
        float[] black = RunAndCopy(model, "scores");
        model.InputBuffer.Fill(1f);
        float[] white = RunAndCopy(model, "scores");

        Assert.Equal(896, black.Length);
        Assert.NotEqual(black, white);
    }

    [Fact]
    public void GetOutput_WithUnknownName_ReportsAnError()
    {
        using OnnxModel model = new(FindModel("blazeface.onnx"), "input", [1, 3, 128, 128]);
        using IDisposableReadOnlyCollection<DisposableNamedOnnxValue> outputs = model.Run();

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => OnnxModel.GetOutput(outputs, "missing").ToArray());

        Assert.Contains("missing", error.Message);
    }

    // DirectML is not part of the referenced package. NEXA must then use the CPU instead of failing.
    [Fact]
    public void Constructor_WhenGpuIsNotAvailable_UsesTheCpu()
    {
        Assert.DoesNotContain("DmlExecutionProvider", OrtEnv.Instance().GetAvailableProviders());

        using OnnxModel model = new(FindModel("blazeface.onnx"), "input", [1, 3, 128, 128], new() { EnableGpuAcceleration = true });

        Assert.Equal(896, RunAndCopy(model, "scores").Length);
    }

    [Fact]
    public void FindRequired_WhenTheModelIsMissing_NamesTheFile()
    {
        FileNotFoundException error = Assert.Throws<FileNotFoundException>(() => ModelFile.FindRequired("models/missing.onnx"));

        Assert.Contains("missing.onnx", error.Message);
    }

    [Fact]
    public void PalmDetector_AllocatesAlmostNothingPerFrame()
    {
        using PalmDetector detector = new(FindModel("palm_detection.onnx"));
        using Mat frame = CreateFrame();

        AssertFewAllocations(() => detector.Detect(frame));
    }

    [Fact]
    public void HandLandmarkEstimator_AllocatesAlmostNothingPerHand()
    {
        using HandLandmarkEstimator estimator = new(FindModel("handpose_estimation.onnx"));
        using Mat frame = CreateFrame();
        PalmDetectionResult palm = new()
        {
            Box = new Rect2f(560, 300, 160, 160),
            Keypoints = Enumerable.Range(0, 7).Select(i => new Point2f(570 + i * 20, 450 - i * 20)).ToArray(),
            Score = 0.9f
        };

        AssertFewAllocations(() => estimator.Estimate(frame, palm));
    }

    // This can happen if a known hand leaves the image. On the right and at the bottom, it used to cause an error.
    [Theory]
    [InlineData(2000, 360)]
    [InlineData(-1000, 360)]
    [InlineData(640, 1500)]
    [InlineData(640, -1000)]
    public void HandLandmarkEstimator_APalmOutsideTheImage_IsNoHand(float x, float y)
    {
        using HandLandmarkEstimator estimator = new(FindModel("handpose_estimation.onnx"));
        using Mat frame = CreateFrame();

        Assert.Null(estimator.Estimate(frame, PalmDetectionResult.FromLandmarks(FakeHandModels.CreateHand(x, y))));
    }

    // The examined part is four times as large as the palm. While it is turned, black corners are added. They must not
    // show what is next to this part.
    [Fact]
    public void HandLandmarkEstimator_OnlyUsesTheExaminedPartOfTheImage()
    {
        using HandLandmarkEstimator estimator = new(FindModel("handpose_estimation.onnx"), confThreshold: 0f);
        PalmDetectionResult palm = PalmDetectionResult.FromLandmarks(FakeHandModels.CreateHand(640, 360, size: 80, rotation: 45));
        Rect part = new((int)palm.Box.X, (int)palm.Box.Y, (int)palm.Box.Width, (int)palm.Box.Height);
        part.Inflate(part.Width * 3 / 2 + 2, part.Height * 3 / 2 + 2);

        using Mat frame = CreateFrame();
        using Mat frameWithOtherBackground = new(frame.Size(), frame.Type(), Scalar.All(255));
        using (Mat source = new(frame, part))
        using (Mat target = new(frameWithOtherBackground, part))
        {
            source.CopyTo(target);
        }

        Assert.Equal(
            estimator.Estimate(frame, palm)!.Landmarks,
            estimator.Estimate(frameWithOtherBackground, palm)!.Landmarks);
    }

    [Fact]
    public void BlazeFaceDetector_AllocatesAlmostNothingPerFrame()
    {
        using BlazeFaceDetector detector = new(FindModel("blazeface.onnx"));
        using Mat frame = CreateFrame();

        AssertFewAllocations(() => detector.Detect(frame));
    }

    [Fact]
    public void FaceLandmarkEstimator_AllocatesAlmostNothingPerFace()
    {
        using FaceLandmarkEstimator estimator = new(FindModel("face_mesh.onnx"));
        using Mat frame = CreateFrame();
        BlazeFaceDetectionResult face = new()
        {
            Box = new Rect2d(540, 200, 200, 200),
            Keypoints = Enumerable.Range(0, 6).Select(i => new Point2f(600 + i * 20, 280)).ToArray()
        };

        AssertFewAllocations(() => estimator.Estimate(frame, face, out _));
    }

    private static string FindModel(string name)
    {
        return ModelFile.FindRequired(Path.Combine("models", name));
    }

    private static Mat CreateFrame()
    {
        return new Mat(720, 1280, MatType.CV_8UC3, new Scalar(60, 90, 120));
    }

    private static float[] RunAndCopy(OnnxModel model, string output)
    {
        using IDisposableReadOnlyCollection<DisposableNamedOnnxValue> outputs = model.Run();
        return OnnxModel.GetOutput(outputs, output).ToArray();
    }

    private static void AssertFewAllocations(Action run)
    {
        const int runs = 10;

        // The first runs also pay for one-time work such as compiling the code.
        for (int i = 0; i < 3; i++)
        {
            run();
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < runs; i++)
        {
            run();
        }

        long bytesPerRun = (GC.GetAllocatedBytesForCurrentThread() - before) / runs;
        Assert.True(bytesPerRun < MaxBytesPerRun, $"Expected less than {MaxBytesPerRun} bytes per run, but got {bytesPerRun}.");
    }
}
