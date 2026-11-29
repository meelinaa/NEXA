using System;
using System.Linq;
using System.Threading.Tasks;
using BenchmarkDotNet.Attributes;
using NEXA.Application.Configuration;
using NEXA.Domain.Tracking.Detection;
using NEXA.Infrastructure.Vision.Detection;
using NEXA.Infrastructure.Vision.Face;
using NEXA.Infrastructure.Vision.Hand;
using NEXA.Infrastructure.Vision.Onnx;
using OpenCvSharp;

namespace NEXA.Benchmarks;

/// <summary>
/// Measures the image recognition for one frame with two hands and one face, with different thread settings.
/// <para>
/// The positions of the hands and the face are fixed, so that all four models always run. The content of the
/// image does not matter for the speed.
/// </para>
/// </summary>
[MemoryDiagnoser]
public class VisionFrameBenchmarks
{
    private readonly PalmDetectionResult _leftPalm = CreatePalm(300);
    private readonly PalmDetectionResult _rightPalm = CreatePalm(800);
    private readonly BlazeFaceDetectionResult _faceBox = new()
    {
        Box = new Rect2d(540, 100, 200, 200),
        Keypoints = Enumerable.Range(0, 6).Select(i => new Point2f(600 + i * 20, 180)).ToArray(),
        Score = 0.9f
    };

    private Mat _frame = null!;
    private PalmDetector _palmDetector = null!;
    private HandLandmarkEstimator _handEstimator = null!;
    private BlazeFaceDetector _faceDetector = null!;
    private FaceLandmarkEstimator _faceEstimator = null!;

    /// <summary>
    /// Number of CPU threads per model. 0 is the ONNX Runtime default.
    /// </summary>
    [Params(0, 2)]
    public int Threads { get; set; }

    /// <summary>
    /// Whether idle threads keep checking for new work.
    /// </summary>
    [Params(true, false)]
    public bool Spinning { get; set; }

    /// <summary>
    /// Loads the models with the current settings.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        TrackingOptions options = new() { IntraOpThreads = Threads, AllowThreadSpinning = Spinning };

        _frame = new Mat(720, 1280, MatType.CV_8UC3);
        Cv2.Randu(_frame, Scalar.All(0), Scalar.All(256));

        _palmDetector = new PalmDetector(ModelFile.FindRequired(options.PalmModelPath), options: options);
        _handEstimator = new HandLandmarkEstimator(ModelFile.FindRequired(options.LandmarkModelPath), options: options);
        _faceDetector = new BlazeFaceDetector(ModelFile.FindRequired(options.FaceDetectionModelPath), options: options);
        _faceEstimator = new FaceLandmarkEstimator(ModelFile.FindRequired(options.FaceMeshModelPath), options: options);
    }

    /// <summary>
    /// Releases the models.
    /// </summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _palmDetector.Dispose();
        _handEstimator.Dispose();
        _faceDetector.Dispose();
        _faceEstimator.Dispose();
        _frame.Dispose();
    }

    /// <summary>
    /// First recognizes the hands, then the face.
    /// </summary>
    [Benchmark(Baseline = true)]
    public void OneAfterAnother()
    {
        RecognizeHands();
        RecognizeFace();
    }

    /// <summary>
    /// Recognizes the hands and the face at the same time, as in the app.
    /// </summary>
    [Benchmark]
    public void InParallel()
    {
        Parallel.Invoke(RecognizeHands, RecognizeFace);
    }

    private void RecognizeHands()
    {
        _palmDetector.Detect(_frame);
        _handEstimator.Estimate(_frame, _leftPalm);
        _handEstimator.Estimate(_frame, _rightPalm);
    }

    private void RecognizeFace()
    {
        _faceDetector.Detect(_frame);
        _faceEstimator.Estimate(_frame, _faceBox, out _);
    }

    private static PalmDetectionResult CreatePalm(float x)
    {
        return new PalmDetectionResult
        {
            Box = new Rect2f(x, 400, 160, 160),
            Keypoints = Enumerable.Range(0, 7).Select(i => new Point2f(x + 10 + i * 20, 550 - i * 20)).ToArray(),
            Score = 0.9f
        };
    }
}
