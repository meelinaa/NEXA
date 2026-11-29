using System;
using System.Collections.Generic;
using System.Diagnostics;
using NEXA.Application.Configuration;
using NEXA.Domain.Filter;
using NEXA.Domain.Tracking.Detection;
using NEXA.Domain.Tracking.Hand;
using NEXA.Infrastructure.Vision.Detection;
using NEXA.Infrastructure.Vision.Onnx;
using OpenCvSharp;

namespace NEXA.Infrastructure.Vision.Hand;

/// <summary>
/// End-to-end hand tracking pipeline orchestrator.
/// <para>
/// <b>What it is:</b> The main pipeline coordinator that bridges the Stage 1 <see cref="PalmDetector"/>,
/// the Stage 2 <see cref="HandLandmarkEstimator"/>, the temporal <see cref="OneEuroFilter"/> smoothing array,
/// and delegates gesture classification to <see cref="HandGestureClassifier"/>.
/// </para>
/// </summary>
public class HandTracker : IDisposable
{
    private readonly PalmDetector? _palmDetector;
    private readonly HandLandmarkEstimator? _landmarkEstimator;
    private readonly Dictionary<int, (OneEuroFilter x, OneEuroFilter y, OneEuroFilter z)> _filters = new();
    private readonly Stopwatch _stopwatch = Stopwatch.StartNew();

    // Zero-allocation reusable object pool for TrackedHand instances and frame result buffer
    private readonly List<TrackedHand> _handsBuffer = new(4);
    private readonly TrackedHand[] _handPool = new TrackedHand[4];

    /// <summary>
    /// Gets or sets a value indicating whether OneEuroFilter smoothing is active. Default is <c>true</c>.
    /// </summary>
    public bool SmoothingEnabled { get; set; } = true;

    /// <summary>
    /// Initializes a new instance of the <see cref="HandTracker"/> class and loads the hand models.
    /// </summary>
    /// <param name="tracking">Model paths and inference settings.</param>
    /// <exception cref="System.IO.FileNotFoundException">One of the hand models is missing.</exception>
    public HandTracker(TrackingOptions tracking)
        : this(
            new PalmDetector(ModelFile.FindRequired(tracking.PalmModelPath), scoreThreshold: 0.50f, nmsThreshold: 0.3f, tracking),
            new HandLandmarkEstimator(ModelFile.FindRequired(tracking.LandmarkModelPath), confThreshold: 0.60f, tracking))
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="HandTracker"/> class with optional detector components.
    /// </summary>
    /// <param name="palmDetector">Optional custom palm detector instance.</param>
    /// <param name="landmarkEstimator">Optional custom landmark estimator instance.</param>
    public HandTracker(PalmDetector? palmDetector = null, HandLandmarkEstimator? landmarkEstimator = null)
    {
        _palmDetector = palmDetector;
        _landmarkEstimator = landmarkEstimator;

        for (int i = 0; i < _handPool.Length; i++)
        {
            _handPool[i] = new TrackedHand
            {
                SmoothedLandmarks2D = new Point2f[21],
                SmoothedLandmarks3D = new Point3f[21]
            };
        }

        for (int i = 0; i < 21; i++)
        {
            // minCutoff = 1.2 aggressively removes still-hand camera noise;
            // beta = 0.05 ensures rapid lag-free response during fast pointer movement
            _filters[i] = (
                new OneEuroFilter(freq: 30, minCutoff: 1.2, beta: 0.05),
                new OneEuroFilter(freq: 30, minCutoff: 1.2, beta: 0.05),
                new OneEuroFilter(freq: 30, minCutoff: 1.2, beta: 0.05)
            );
        }
    }

    /// <summary>
    /// Processes a single camera video frame through the complete hand tracking pipeline.
    /// </summary>
    /// <param name="frame">The raw camera image frame (BGR Mat).</param>
    /// <returns>A list of tracked hand instances containing smoothed landmarks and classified gestures.</returns>
    public List<TrackedHand> ProcessFrame(Mat frame)
    {
        _handsBuffer.Clear();
        if (_palmDetector == null || _landmarkEstimator == null)
        {
            return _handsBuffer;
        }

        List<PalmDetectionResult> palms = _palmDetector.Detect(frame);
        double timestamp = _stopwatch.Elapsed.TotalSeconds;

        int handIndex = 0;
        foreach (PalmDetectionResult palm in palms)
        {
            if (handIndex >= _handPool.Length) break;

            HandLandmarkResult? landmarkResult = _landmarkEstimator.Estimate(frame, palm);
            if (landmarkResult == null)
            {
                continue;
            }

            TrackedHand tracked = _handPool[handIndex++];
            tracked.RawResult = landmarkResult;

            // Apply 1€ adaptive filtering to all 21 joints in-place without new array allocations
            for (int i = 0; i < 21; i++)
            {
                Point3f pt = landmarkResult.Landmarks[i];
                if (SmoothingEnabled)
                {
                    float sx = (float)_filters[i].x.Filter(pt.X, timestamp);
                    float sy = (float)_filters[i].y.Filter(pt.Y, timestamp);
                    float sz = (float)_filters[i].z.Filter(pt.Z, timestamp);
                    tracked.SmoothedLandmarks2D[i] = new Point2f(sx, sy);
                    tracked.SmoothedLandmarks3D[i] = new Point3f(sx, sy, sz);
                }
                else
                {
                    tracked.SmoothedLandmarks2D[i] = landmarkResult.Landmarks2D[i];
                    tracked.SmoothedLandmarks3D[i] = pt;
                }
            }

            // Classify hand pose gesture via specialized anatomical classifier
            tracked.Gesture = HandGestureClassifier.Classify(tracked);
            _handsBuffer.Add(tracked);
        }

        // Reset filter states when no hands are in the scene to prevent interpolation drift
        if (palms.Count == 0)
        {
            foreach ((OneEuroFilter x, OneEuroFilter y, OneEuroFilter z) in _filters.Values)
            {
                x.Reset();
                y.Reset();
                z.Reset();
            }
        }

        return _handsBuffer;
    }

    /// <summary>
    /// Runs both hand models once, so that the first real frame is not slowed down.
    /// </summary>
    public void WarmUp()
    {
        _palmDetector?.WarmUp();
        _landmarkEstimator?.WarmUp();
    }

    /// <summary>
    /// Releases the ONNX Runtime sessions for both palm and landmark models.
    /// </summary>
    public void Dispose()
    {
        _palmDetector?.Dispose();
        _landmarkEstimator?.Dispose();
        GC.SuppressFinalize(this);
    }
}
