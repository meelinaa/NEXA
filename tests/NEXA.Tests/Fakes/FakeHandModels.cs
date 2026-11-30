using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NEXA.Domain.Tracking.Hand;
using NEXA.Infrastructure.Vision.Detection;
using NEXA.Infrastructure.Vision.Hand;
using NEXA.TestSupport;
using OpenCvSharp;

namespace NEXA.Tests.Fakes;

/// <summary>
/// Replaces both hand models. It behaves like the real ones: The search finds every hand. Landmarks are only found
/// near a hand, and they become less accurate with the distance. From half a palm size, left and right are mixed up.
/// </summary>
internal sealed class FakeHandModels : IPalmDetector, IHandLandmarkEstimator
{
    /// <summary>
    /// Gets the hands that are visible at the moment.
    /// </summary>
    public List<HandLandmarkResult> Hands { get; } = [];

    /// <summary>
    /// Gets or sets something that looks like a hand from up close, such as an elbow. The search does not find it.
    /// </summary>
    public HandLandmarkResult? SimilarObject { get; set; }

    /// <summary>
    /// Gets palms that the search finds in addition to the hands.
    /// </summary>
    public List<PalmDetectionResult> OtherPalms { get; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the search finds nothing.
    /// </summary>
    public bool IsSearchBlind { get; set; }

    /// <summary>
    /// Gets or sets the results of the search. By default, it finds all hands exactly.
    /// </summary>
    public List<PalmDetectionResult>? SearchResults { get; set; }

    /// <summary>
    /// Gets or sets how far the landmarks are off, as a share of the distance between the hand and the examined part.
    /// </summary>
    public float ErrorShare { get; set; } = 0.1f;

    /// <summary>
    /// Gets or sets how far the landmarks are off if the part of the image comes from a search, in pixels.
    /// </summary>
    public float SearchError { get; set; }

    /// <summary>
    /// Gets or sets how far the hand can be away from a palm of a search, in palm sizes.
    /// </summary>
    public float SearchRange { get; set; } = 0.75f;

    /// <summary>
    /// Gets or sets a function that returns the landmarks for a palm. By default, they depend on the visible hands.
    /// </summary>
    public Func<PalmDetectionResult, HandLandmarkResult?>? GetLandmarks { get; set; }

    /// <summary>
    /// Gets or sets the number of searches.
    /// </summary>
    public int SearchCount { get; set; }

    /// <summary>
    /// Gets all palms for which landmarks were requested.
    /// </summary>
    public List<PalmDetectionResult> Examined { get; } = [];

    /// <summary>
    /// Gets or sets an error that occurs the next time landmarks are requested.
    /// </summary>
    public Exception? NextError { get; set; }

    /// <summary>
    /// Creates a hand.
    /// </summary>
    public static HandLandmarkResult CreateHand(
        float x,
        float y = 360,
        float size = 100,
        double rotation = 0,
        bool isLeft = false,
        float confidence = 0.9f)
    {
        Vector2[] landmarks = HandPoses.Create(HandPose.Open, x, y, size, rotation).SmoothedLandmarks2D;
        return new HandLandmarkResult
        {
            Landmarks2D = landmarks,
            Landmarks = Array.ConvertAll(landmarks, point => new Vector3(point, 0)),
            Confidence = confidence,
            HandednessScore = isLeft ? 0.1f : 0.9f
        };
    }

    /// <summary>
    /// Creates the palm that a search finds for a hand.
    /// </summary>
    public static PalmDetectionResult CreatePalm(HandLandmarkResult hand)
    {
        PalmDetectionResult palm = PalmDetectionResult.FromLandmarks(hand);
        return new PalmDetectionResult { Box = palm.Box, Keypoints = palm.Keypoints, Score = palm.Score };
    }

    /// <inheritdoc />
    public List<PalmDetectionResult> Detect(Mat image)
    {
        SearchCount++;
        return IsSearchBlind ? [] : SearchResults ?? [.. OtherPalms, .. Hands.Select(CreatePalm)];
    }

    /// <inheritdoc />
    public HandLandmarkResult? Estimate(Mat frame, PalmDetectionResult palm)
    {
        Examined.Add(palm);
        if (NextError is { } error)
        {
            NextError = null;
            throw error;
        }

        if (GetLandmarks != null)
        {
            return GetLandmarks(palm);
        }

        PalmPose pose = PalmPose.Of(palm);
        IEnumerable<HandLandmarkResult> candidates = SimilarObject == null ? Hands : [.. Hands, SimilarObject];
        HandLandmarkResult? hand = candidates.MinBy(hand => Vector2.Distance(PalmPose.Of(hand).Center, pose.Center));
        if (hand == null || !pose.IsSimilarTo(PalmPose.Of(hand), palm.IsFromLandmarks ? 0.75 : SearchRange))
        {
            return null;
        }

        Vector2 offset = pose.Center - PalmPose.Of(hand).Center;
        Vector2 inaccuracy = offset * ErrorShare + new Vector2(palm.IsFromLandmarks ? 0 : SearchError, 0);
        bool isSideCorrect = offset.Length() < pose.Size * 0.5f;
        return new HandLandmarkResult
        {
            Landmarks2D = Array.ConvertAll(hand.Landmarks2D, point => point + inaccuracy),
            Landmarks = Array.ConvertAll(hand.Landmarks, point => point + new Vector3(inaccuracy, 0)),
            Confidence = hand.Confidence,
            HandednessScore = isSideCorrect ? hand.HandednessScore : 1 - hand.HandednessScore
        };
    }

    /// <inheritdoc />
    public void WarmUp()
    {
    }

    /// <inheritdoc />
    public void Dispose()
    {
    }
}
