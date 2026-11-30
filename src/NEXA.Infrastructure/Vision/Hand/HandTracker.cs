using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NEXA.Application.Configuration;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Hand;
using NEXA.Infrastructure.Vision.Detection;
using NEXA.Infrastructure.Vision.Onnx;
using OpenCvSharp;

namespace NEXA.Infrastructure.Vision.Hand;

/// <summary>
/// Finds and follows all hands.
/// <para>
/// <b>How it works:</b> Searching the whole image for palms takes about as long as finding the landmarks of one hand.
/// NEXA therefore only searches when it has to. Known hands are found with their landmarks from the previous frame.
/// The search only runs:
/// <list type="bullet">
/// <item>while no hand is known,</item>
/// <item>while a known hand is missing,</item>
/// <item>if a hand is uncertain, or has moved, turned or changed its size a lot since the previous frame,</item>
/// <item>and otherwise in the first frame after 100 ms, to find new hands.</item>
/// </list>
/// </para>
/// <para>
/// <b>Less jitter:</b> While a hand stays almost still, the same part of the image is examined again. Otherwise, small
/// differences would change this part, and the new part would change the landmarks again. This only applies to parts
/// that were calculated from landmarks, because a search finds less suitable ones.
/// </para>
/// </summary>
public sealed class HandTracker : IDisposable
{
    /// <summary>
    /// After this time, the next frame is searched for new hands.
    /// </summary>
    internal static readonly TimeSpan SearchInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// The largest number of palms that are examined more closely in each frame. This limits the time per frame.
    /// It is higher than the number of hands, because one hand can be detected several times.
    /// </summary>
    private const int MaxEstimates = 6;

    /// <summary>
    /// While a hand changes by less than this, the same part of the image is used. For the meaning of this value,
    /// see <see cref="PalmPose.IsSimilarTo"/>.
    /// </summary>
    private const double StillTolerance = 0.05;

    /// <summary>
    /// If a hand changes by more than this between two frames, it is fast. Its old part of the image no longer fits,
    /// so the landmarks would be less accurate. In videos with real hands, their error was about 10 % larger between
    /// 0.125 and 0.2, and about 50 % larger between 0.2 and 0.25.
    /// </summary>
    private const double FastTolerance = 0.15;

    /// <summary>
    /// If a followed hand is less certain than this, it is searched again. For example, an elbow can look like a hand.
    /// </summary>
    private const double ReliableConfidence = 0.8;

    /// <summary>
    /// A palm that is closer than this to a known hand belongs to this hand, in palm sizes. It is usually much closer
    /// (0.17 on average in test photos), but not for small or blurry hands. Otherwise, the same hand would be examined
    /// again as a new one.
    /// </summary>
    private const double SamePalmDistance = 1.0;

    /// <summary>
    /// Two results that are closer than this show the same hand, in palm sizes.
    /// </summary>
    private const double SameHandDistance = 0.5;

    /// <summary>
    /// A fast hand can move this far between two frames, in palm sizes.
    /// </summary>
    private const double FastHandDistance = 1.5;

    private readonly IPalmDetector? _palmDetector;
    private readonly IHandLandmarkEstimator? _landmarkEstimator;
    private readonly HandTrackManager _tracks;
    private readonly GestureTimer _sinceLastSearch;

    // Reused for every frame
    private readonly List<FoundHand> _knownHands = [with(capacity: HandTrackManager.MaxHands)];
    private readonly List<FoundHand> _found = [with(capacity: MaxEstimates)];
    private readonly List<(FoundHand Known, FoundHand? Hand)> _uncertain = [with(capacity: HandTrackManager.MaxHands)];
    private readonly List<HandLandmarkResult> _detections = [with(capacity: MaxEstimates)];
    private readonly List<TrackedHand> _hands = [with(capacity: HandTrackManager.MaxHands)];
    private Size _frameSize;
    private int _estimateCount;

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
    /// Initializes a new instance of the <see cref="HandTracker"/> class with custom models, for example in tests.
    /// </summary>
    /// <param name="palmDetector">Optional palm detector. Without it, no hands are found.</param>
    /// <param name="landmarkEstimator">Optional landmark estimator. Without it, no hands are found.</param>
    /// <param name="filtering">Optional smoothing settings. The defaults are used if none are given.</param>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    internal HandTracker(
        IPalmDetector? palmDetector = null,
        IHandLandmarkEstimator? landmarkEstimator = null,
        FilterOptions? filtering = null,
        TimeProvider? time = null)
    {
        filtering ??= new FilterOptions();
        time ??= TimeProvider.System;

        _palmDetector = palmDetector;
        _landmarkEstimator = landmarkEstimator;
        _tracks = new HandTrackManager(filtering.MinCutoffFrequency, filtering.BetaSpeedCoefficient, time);
        _sinceLastSearch = new GestureTimer(time);
    }

    /// <summary>
    /// Finds all hands in the next frame.
    /// </summary>
    /// <param name="frame">The raw camera image frame (BGR Mat).</param>
    /// <returns>The visible hands with smoothed landmarks and gestures. The primary hand comes first. The list and its hands are reused for the next frame.</returns>
    public List<TrackedHand> ProcessFrame(Mat frame)
    {
        _found.Clear();
        _detections.Clear();
        _estimateCount = 0;

        if (_palmDetector != null)
        {
            FindHands(frame, _palmDetector);
        }

        foreach (FoundHand found in _found)
        {
            _detections.Add(found.Landmarks);
        }

        _tracks.Update(_detections, _hands);

        foreach (TrackedHand hand in _hands)
        {
            hand.Gesture = HandGestureClassifier.Classify(hand);
            _knownHands.Add(_found.Find(found => found.Landmarks == hand.RawResult)!);
        }

        return _hands;
    }

    private void FindHands(Mat frame, IPalmDetector detector)
    {
        // The positions only make sense in an image of the same size. This changes with the camera.
        FoundHand[] knownHands = frame.Size() == _frameSize ? [.. _knownHands] : [];
        _frameSize = frame.Size();

        // Cleared before anything can fail. Otherwise, a hand that causes an error would cause it in every frame.
        _knownHands.Clear();
        _uncertain.Clear();

        foreach (FoundHand known in knownHands)
        {
            // Fast hands would usually have to be examined again after a search, so they are searched first.
            FoundHand? hand = known.IsFast ? null : Examine(frame, known.NextPalm, known);
            if (hand is { IsReliable: true })
            {
                _found.Add(hand);
            }
            else
            {
                _uncertain.Add((known, hand));
            }
        }

        bool areAllFound = knownHands.Length > 0 && _uncertain.Count == 0;
        if (!areAllFound || _tracks.HasMissingHands || _sinceLastSearch.Elapsed >= SearchInterval)
        {
            _sinceLastSearch.Restart();
            MatchPalms(frame, detector.Detect(frame));
        }
    }

    /// <summary>
    /// Matches the palms from a search to the hands. Each hand can only have one palm.
    /// </summary>
    private void MatchPalms(Mat frame, List<PalmDetectionResult> palms)
    {
        foreach (FoundHand hand in _found)
        {
            TakeClosest(palms, hand.Pose, SamePalmDistance);
        }

        _uncertain.RemoveAll(hand => FindAgain(frame, palms, hand.Known, hand.Hand));

        // The remaining palms may belong to new hands
        foreach (PalmDetectionResult palm in palms)
        {
            if (Examine(frame, palm, known: null) is { } hand)
            {
                _found.Add(hand);
            }
        }

        // The search often misses a fist or a hand at the edge of the image. Its old part of the image still shows it,
        // unless another hand is there by now.
        foreach ((FoundHand known, FoundHand? uncertain) in _uncertain)
        {
            FoundHand? hand = known.IsFast ? Examine(frame, known.NextPalm, known) : uncertain;
            if (hand != null && !_found.Exists(other => IsClose(other.Pose, hand.Pose, SameHandDistance)))
            {
                _found.Add(hand);
            }
        }
    }

    /// <summary>
    /// Looks for an uncertain hand among the palms from a search.
    /// </summary>
    /// <returns><c>true</c> if it was found.</returns>
    private bool FindAgain(Mat frame, List<PalmDetectionResult> palms, FoundHand known, FoundHand? followed)
    {
        // Its new position can be wrong. For example, it can be on the other hand. So only its last position counts.
        PalmDetectionResult? palm = TakeClosest(palms, known.Pose, FastHandDistance);
        FoundHand? hand = palm != null ? Choose(frame, palm, known, followed) : null;
        if (hand == null)
        {
            return false;
        }

        // If it shows the other side somewhere else, it is another hand. The search may have missed the known one.
        bool isOtherHand = hand.Landmarks.Handedness != known.Landmarks.Handedness &&
                           !IsClose(known.Pose, hand.Pose, SameHandDistance);
        _found.Add(isOtherHand ? hand with { LastPose = null } : hand);
        return !isOtherHand;
    }

    /// <summary>
    /// Chooses between the result of the old part of the image and the palm from a search.
    /// </summary>
    private FoundHand? Choose(Mat frame, PalmDetectionResult palm, FoundHand known, FoundHand? followed)
    {
        // After a search, landmarks can change a lot even if the hand is still, because they define a more suitable
        // part of the image. If two searches in a row find it at the same place, it has not moved. The same applies if
        // this change was already rejected before, because a real movement never repeats exactly. Otherwise, the
        // landmarks of a still hand could keep jumping between the same positions.
        PalmPose searchPose = PalmPose.Of(palm);
        bool isStill = known.SearchPose?.IsSimilarTo(searchPose, FastTolerance) == true;
        bool isRepeated = followed != null && known.RejectedPose?.IsSimilarTo(followed.Pose, StillTolerance) == true;

        if ((isStill || isRepeated) && followed is { IsCertain: true })
        {
            return followed with { LastPose = null, SearchPose = searchPose };
        }

        FoundHand? hand = Examine(frame, palm, known);
        return hand != null && followed != null ? hand with { RejectedPose = followed.Pose } : hand;
    }

    /// <summary>
    /// Finds the palm of a hand and removes it from the list.
    /// </summary>
    /// <returns>The closest palm, or <c>null</c> if none is close enough.</returns>
    private static PalmDetectionResult? TakeClosest(List<PalmDetectionResult> palms, PalmPose hand, double maxDistance)
    {
        PalmDetectionResult? closest = palms.MinBy(palm => Vector2.Distance(PalmPose.Of(palm).Center, hand.Center));
        if (closest == null || !IsClose(hand, PalmPose.Of(closest), maxDistance))
        {
            return null;
        }

        palms.Remove(closest);
        return closest;
    }

    private static bool IsClose(PalmPose hand, PalmPose other, double maxDistance)
    {
        return Vector2.Distance(hand.Center, other.Center) <= hand.Size * maxDistance;
    }

    /// <summary>
    /// Looks for a hand in the given part of the image, unless too many palms have already been examined in this frame.
    /// </summary>
    /// <param name="frame">The camera image.</param>
    /// <param name="palm">Defines the part of the image.</param>
    /// <param name="known">The same hand in the previous frame, if it was visible there.</param>
    private FoundHand? Examine(Mat frame, PalmDetectionResult palm, FoundHand? known)
    {
        return _estimateCount++ < MaxEstimates && _landmarkEstimator?.Estimate(frame, palm) is { } landmarks
            ? new FoundHand(landmarks, palm) { LastPose = known?.Pose, RejectedPose = known?.RejectedPose }
            : null;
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
    }

    /// <summary>
    /// A hand in one frame.
    /// </summary>
    /// <param name="Landmarks">The landmarks.</param>
    /// <param name="Palm">Defines the part of the image in which the hand was found.</param>
    private sealed record FoundHand(HandLandmarkResult Landmarks, PalmDetectionResult Palm)
    {
        /// <summary>
        /// Gets the position, size and direction of the palm.
        /// </summary>
        public PalmPose Pose { get; } = PalmPose.Of(Landmarks);

        /// <summary>
        /// Gets where a search found the palm of this hand in the same frame, if it was needed.
        /// </summary>
        public PalmPose? SearchPose { get; init; } = Palm.IsFromLandmarks ? null : PalmPose.Of(Palm);

        /// <summary>
        /// Gets where the hand was in the previous frame, if it was visible there.
        /// </summary>
        public PalmPose? LastPose { get; init; }

        /// <summary>
        /// Gets where the hand would have been if the last large change had not been rejected, if there was one.
        /// </summary>
        public PalmPose? RejectedPose { get; init; }

        /// <summary>
        /// Gets a value indicating whether the hand has changed a lot since the previous frame.
        /// </summary>
        public bool IsFast => LastPose?.IsSimilarTo(Pose, FastTolerance) == false;

        /// <summary>
        /// Gets a value indicating whether this is most likely a hand.
        /// </summary>
        public bool IsCertain => Landmarks.Confidence >= ReliableConfidence;

        /// <summary>
        /// Gets a value indicating whether this hand can be followed without a search.
        /// </summary>
        public bool IsReliable => IsCertain && !IsFast;

        /// <summary>
        /// Gets the palm that defines the part of the image to examine in the next frame. Landmarks define it more
        /// precisely than a search, so a palm from a search is never kept.
        /// </summary>
        public PalmDetectionResult NextPalm =>
            Palm.IsFromLandmarks && PalmPose.Of(Palm).IsSimilarTo(Pose, StillTolerance)
                ? Palm
                : PalmDetectionResult.FromLandmarks(Landmarks);
    }
}
