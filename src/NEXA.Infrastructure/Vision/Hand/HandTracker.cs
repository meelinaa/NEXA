using System;
using System.Collections.Generic;
using NEXA.Application.Configuration;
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
/// the Stage 2 <see cref="HandLandmarkEstimator"/>, the <see cref="HandTrackManager"/>, which follows and smooths each hand,
/// and delegates gesture classification to <see cref="HandGestureClassifier"/>.
/// </para>
/// </summary>
public class HandTracker : IDisposable
{
    /// <summary>
    /// The largest number of palms that are examined more closely in each frame. This limits the time per frame.
    /// It is higher than the number of hands, because one hand can be detected several times.
    /// </summary>
    private const int MaxPalms = 6;

    private readonly PalmDetector? _palmDetector;
    private readonly HandLandmarkEstimator? _landmarkEstimator;
    private readonly HandTrackManager _tracks;

    // Reused for every frame
    private readonly List<HandLandmarkResult> _detections = new(MaxPalms);
    private readonly List<TrackedHand> _hands = new(HandTrackManager.MaxHands);

    /// <summary>
    /// Gets or sets a value indicating whether OneEuroFilter smoothing is active. Default is <c>true</c>.
    /// </summary>
    public bool SmoothingEnabled
    {
        get => _tracks.SmoothingEnabled;
        set => _tracks.SmoothingEnabled = value;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="HandTracker"/> class and loads the hand models.
    /// </summary>
    /// <param name="tracking">Model paths and inference settings.</param>
    /// <param name="filtering">Optional smoothing settings. The defaults are used if none are given.</param>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    /// <exception cref="System.IO.FileNotFoundException">One of the hand models is missing.</exception>
    public HandTracker(TrackingOptions tracking, FilterOptions? filtering = null, TimeProvider? time = null)
        : this(
            new PalmDetector(ModelFile.FindRequired(tracking.PalmModelPath), scoreThreshold: 0.50f, nmsThreshold: 0.3f, tracking),
            new HandLandmarkEstimator(ModelFile.FindRequired(tracking.LandmarkModelPath), confThreshold: 0.60f, tracking),
            filtering,
            time)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="HandTracker"/> class with optional detector components.
    /// </summary>
    /// <param name="palmDetector">Optional custom palm detector instance. Without it, no hands are found.</param>
    /// <param name="landmarkEstimator">Optional custom landmark estimator instance. Without it, no hands are found.</param>
    /// <param name="filtering">Optional smoothing settings. The defaults are used if none are given.</param>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    public HandTracker(
        PalmDetector? palmDetector = null,
        HandLandmarkEstimator? landmarkEstimator = null,
        FilterOptions? filtering = null,
        TimeProvider? time = null)
    {
        filtering ??= new FilterOptions();

        _palmDetector = palmDetector;
        _landmarkEstimator = landmarkEstimator;
        _tracks = new HandTrackManager(filtering.MinCutoffFrequency, filtering.BetaSpeedCoefficient, time);
    }

    /// <summary>
    /// Processes a single camera video frame through the complete hand tracking pipeline.
    /// </summary>
    /// <param name="frame">The raw camera image frame (BGR Mat).</param>
    /// <returns>The visible hands with smoothed landmarks and gestures. The primary hand comes first. The list and its hands are reused for the next frame.</returns>
    public List<TrackedHand> ProcessFrame(Mat frame)
    {
        _detections.Clear();

        if (_palmDetector != null && _landmarkEstimator != null)
        {
            List<PalmDetectionResult> palms = _palmDetector.Detect(frame);
            for (int i = 0; i < Math.Min(palms.Count, MaxPalms); i++)
            {
                HandLandmarkResult? result = _landmarkEstimator.Estimate(frame, palms[i]);
                if (result != null)
                {
                    _detections.Add(result);
                }
            }
        }

        _tracks.Update(_detections, _hands);

        foreach (TrackedHand hand in _hands)
        {
            hand.Gesture = HandGestureClassifier.Classify(hand);
        }

        return _hands;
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
