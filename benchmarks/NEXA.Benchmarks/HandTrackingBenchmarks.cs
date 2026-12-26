using System;
using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.Time.Testing;
using NEXA.Application.Configuration;
using NEXA.Infrastructure.Vision.Detection;
using NEXA.Infrastructure.Vision.Hand;
using NEXA.Infrastructure.Vision.Onnx;
using NEXA.Tests.Fakes;
using NEXA.TestSupport;
using OpenCvSharp;

namespace NEXA.Benchmarks;

/// <summary>
/// Measures how long it takes to find two moving hands in one frame of a 30 FPS camera. The real models recognize
/// the drawn hands. Searching every frame is how NEXA used to work.
/// </summary>
[MemoryDiagnoser]
public class HandTrackingBenchmarks
{
    private const int FrameCount = 60;
    private const float HandSize = 110;

    private readonly Mat[] _frames = new Mat[FrameCount];
    private readonly FakeTimeProvider _time = new();

    private PalmDetector _palmDetector = null!;
    private HandLandmarkEstimator _handEstimator = null!;
    private HandTracker _tracker = null!;

    /// <summary>
    /// How far both hands move between two frames, in palm sizes. From 0.15, a hand counts as fast.
    /// </summary>
    [Params(0.02f, 0.3f)]
    public float Movement { get; set; }

    /// <summary>
    /// Loads the models and draws the frames. Both hands move in circles and end where they started.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        TrackingOptions options = new();
        _palmDetector = new PalmDetector(ModelFile.FindRequired(options.PalmModelPath), 0.50f, 0.3f, options);
        _handEstimator = new HandLandmarkEstimator(ModelFile.FindRequired(options.LandmarkModelPath), 0.60f, options);
        _tracker = new HandTracker(options, time: _time);

        int circles = Movement < 0.1f ? 1 : 4;
        float radius = Movement * HandSize * FrameCount / (2 * MathF.PI * circles);

        for (int i = 0; i < FrameCount; i++)
        {
            (float y, float x) = MathF.SinCos(2 * MathF.PI * circles * i / FrameCount);
            _frames[i] = new Mat(720, 1280, MatType.CV_8UC3, Scalar.All(120));
            DrawnHand.Draw(_frames[i], HandPose.Open, 350 + radius * x, 400 + radius * y, HandSize);
            DrawnHand.Draw(_frames[i], HandPose.Open, 930 + radius * x, 400 + radius * y, HandSize, isMirrored: true);
        }

        CheckHands(nameof(SearchEveryFrame), SearchEveryFrame());
        CheckHands(nameof(FollowHands), FollowHands());
    }

    /// <summary>
    /// Releases the models and the frames.
    /// </summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _tracker.Dispose();
        _handEstimator.Dispose();
        _palmDetector.Dispose();

        foreach (Mat frame in _frames)
        {
            frame.Dispose();
        }
    }

    /// <summary>
    /// Searches the whole image in every frame and then examines every palm.
    /// </summary>
    /// <returns>The number of hands in all frames.</returns>
    [Benchmark(Baseline = true, OperationsPerInvoke = FrameCount)]
    public int SearchEveryFrame()
    {
        int hands = 0;
        foreach (Mat frame in _frames)
        {
            foreach (PalmDetectionResult palm in _palmDetector.Detect(frame))
            {
                hands += _handEstimator.Estimate(frame, palm) == null ? 0 : 1;
            }
        }

        return hands;
    }

    /// <summary>
    /// Follows known hands and only searches when it has to, as in the app.
    /// </summary>
    /// <returns>The number of hands in all frames.</returns>
    [Benchmark(OperationsPerInvoke = FrameCount)]
    public int FollowHands()
    {
        int hands = 0;
        foreach (Mat frame in _frames)
        {
            _time.Advance(TimeSpan.FromSeconds(1.0 / 30.0));
            hands += _tracker.ProcessFrame(frame).Count;
        }

        return hands;
    }

    // Otherwise, the results could not be compared.
    private static void CheckHands(string method, int hands)
    {
        if (hands != 2 * FrameCount)
        {
            throw new InvalidOperationException($"{method} found {hands} hands instead of {2 * FrameCount}.");
        }
    }
}
