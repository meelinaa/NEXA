using System;
using System.Collections.Generic;
using System.Numerics;
using NEXA.Domain.Filter;
using NEXA.Domain.Timing;

namespace NEXA.Domain.Tracking.Hand;

/// <summary>
/// Follows every hand from frame to frame.
/// <list type="bullet">
/// <item>Each hand keeps its number and its own filters. With shared filters, the positions of two hands would mix.</item>
/// <item>A hand that was detected twice only counts once, even if it looks like a left and a right hand.</item>
/// <item>One hand controls the gestures with one hand. The control only moves to the other hand after the first one
/// has been missing for a moment.</item>
/// </list>
/// </summary>
public sealed class HandTrackManager
{
    /// <summary>
    /// The largest number of hands that are followed at the same time.
    /// </summary>
    public const int MaxHands = 4;

    /// <summary>
    /// How long a hand may be missing before it is forgotten.
    /// </summary>
    public static readonly TimeSpan MaxMissingTime = TimeSpan.FromMilliseconds(300);

    // All distances are multiples of the palm size (wrist to the base of the middle finger).
    // Measured with test photos for the same side: duplicates are at most 1.06 apart, two real hands at least 1.66.
    private const double DuplicateDistance = 1.25;

    // The model sometimes mixes up left and right, especially for small or blurry hands. With drawn hands, duplicates
    // with different sides were at most 0.56 apart. A larger limit would lose real hands that are close together.
    private const double OtherSideDuplicateDistance = 0.75;

    // Before two hands touch, each of them is at most this far away from the middle between them.
    private const double TouchingHandDistance = 2.0;

    // Even a very fast hand moves less than this between two frames.
    private const double MaxMovement = 4.0;

    // Left and right are sometimes mixed up, so a different side makes a match less likely but not impossible.
    private const double OtherSidePenalty = 1.0;

    private readonly HandTrack[] _tracks = new HandTrack[MaxHands];
    private readonly List<HandLandmarkResult> _accepted = [];
    private readonly List<(double Cost, HandTrack Track, HandLandmarkResult Detection)> _candidates = [];
    private readonly GestureTimer _clock;
    private HandTrack? _primary;
    private int _nextId = 1;
    private long _frame;

    /// <summary>
    /// Initializes a new instance of the <see cref="HandTrackManager"/> class.
    /// </summary>
    /// <param name="minCutoff">Minimum cutoff frequency of the smoothing filters in Hz. Lower values reduce jitter.</param>
    /// <param name="beta">Speed coefficient of the smoothing filters. Higher values reduce the delay of fast movements.</param>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    public HandTrackManager(double minCutoff = 1.2, double beta = 0.05, TimeProvider? time = null)
    {
        for (int i = 0; i < _tracks.Length; i++)
        {
            _tracks[i] = new HandTrack(minCutoff, beta);
        }

        _clock = new GestureTimer(time ?? TimeProvider.System);
        _clock.Restart();
    }

    /// <summary>
    /// Gets or sets a value indicating whether the positions are smoothed.
    /// </summary>
    public bool SmoothingEnabled { get; set; } = true;

    /// <summary>
    /// Gets a value indicating whether a hand was visible a moment ago, but not in the last frame.
    /// </summary>
    public bool HasMissingHands => Array.Exists(_tracks, track => track.IsActive && !IsVisible(track));

    /// <summary>
    /// Processes the detected hands of the current frame.
    /// </summary>
    /// <param name="detections">All detected hands, including possible duplicates.</param>
    /// <param name="hands">Receives the visible hands. The primary hand comes first, followed by the others in the order
    /// in which they appeared. The hand objects are reused for the next frame.</param>
    public void Update(IEnumerable<HandLandmarkResult> detections, List<TrackedHand> hands)
    {
        TimeSpan now = _clock.Elapsed;
        _frame++;

        ForgetMissingHands(now);
        AcceptWithoutDuplicates(detections);
        MatchKnownHands(now);
        AddNewHands(now);
        SelectPrimaryHand();

        hands.Clear();
        foreach (HandTrack track in _tracks)
        {
            if (IsVisible(track))
            {
                track.Hand.IsPrimary = track == _primary;
                hands.Add(track.Hand);
            }
        }

        hands.Sort(static (a, b) => a.IsPrimary != b.IsPrimary ? b.IsPrimary.CompareTo(a.IsPrimary) : a.Id.CompareTo(b.Id));
    }

    private void ForgetMissingHands(TimeSpan now)
    {
        foreach (HandTrack track in _tracks)
        {
            if (track.IsActive && now - track.LastSeen > MaxMissingTime)
            {
                track.IsActive = false;
            }
        }

        if (_primary is { IsActive: false })
        {
            _primary = null;
        }
    }

    private void AcceptWithoutDuplicates(IEnumerable<HandLandmarkResult> detections)
    {
        _accepted.Clear();
        _accepted.AddRange(detections);

        // The most reliable detection of each hand is kept.
        _accepted.Sort(static (a, b) => b.Confidence.CompareTo(a.Confidence));
        for (int i = 0; i < _accepted.Count; i++)
        {
            HandLandmarkResult kept = _accepted[i];
            for (int j = _accepted.Count - 1; j > i; j--)
            {
                if (IsDuplicate(kept, _accepted[j]))
                {
                    _accepted.RemoveAt(j);
                }
            }
        }
    }

    private bool IsDuplicate(HandLandmarkResult a, HandLandmarkResult b)
    {
        double size = Math.Max(GetPalmSize(a), GetPalmSize(b));
        double distance = Vector2.Distance(GetCenter(a), GetCenter(b));
        if (a.Handedness == b.Handedness)
        {
            return distance < size * DuplicateDistance;
        }

        // When clapping, a real left and right hand are just as close together. But both were already visible nearby.
        Vector2 middle = (GetCenter(a) + GetCenter(b)) / 2f;
        return distance < size * OtherSideDuplicateDistance && CountKnownHands(middle, size * TouchingHandDistance) < 2;
    }

    private int CountKnownHands(Vector2 position, double maxDistance)
    {
        int count = 0;
        foreach (HandTrack track in _tracks)
        {
            if (track.IsActive && Vector2.Distance(track.Center, position) <= maxDistance)
            {
                count++;
            }
        }

        return count;
    }

    private void MatchKnownHands(TimeSpan now)
    {
        _candidates.Clear();
        foreach (HandTrack track in _tracks)
        {
            if (!track.IsActive)
            {
                continue;
            }

            foreach (HandLandmarkResult detection in _accepted)
            {
                double movement = Vector2.Distance(track.Center, GetCenter(detection)) / Math.Max(1.0, track.PalmSize);
                double cost = movement + (track.Side == detection.Handedness ? 0.0 : OtherSidePenalty);
                if (cost <= MaxMovement)
                {
                    _candidates.Add((cost, track, detection));
                }
            }
        }

        // The best matches are assigned first.
        _candidates.Sort(static (a, b) => a.Cost.CompareTo(b.Cost));
        foreach ((_, HandTrack track, HandLandmarkResult detection) in _candidates)
        {
            if (!IsVisible(track) && _accepted.Remove(detection))
            {
                track.Update(detection, now, _frame, SmoothingEnabled);
            }
        }
    }

    private void AddNewHands(TimeSpan now)
    {
        foreach (HandLandmarkResult detection in _accepted)
        {
            HandTrack? free = Array.Find(_tracks, static track => !track.IsActive);
            if (free == null)
            {
                return;
            }

            free.Start(_nextId++);
            free.Update(detection, now, _frame, SmoothingEnabled);
        }
    }

    // While the primary hand is missing for a moment, no other hand takes over.
    private void SelectPrimaryHand()
    {
        if (_primary != null)
        {
            return;
        }

        foreach (HandTrack track in _tracks)
        {
            if (IsVisible(track) && (_primary == null || track.Hand.Id < _primary.Hand.Id))
            {
                _primary = track;
            }
        }
    }

    private bool IsVisible(HandTrack track)
    {
        return track.IsActive && track.LastFrame == _frame;
    }

    private static Vector2 GetCenter(HandLandmarkResult hand)
    {
        return hand.Landmarks2D[9];
    }

    private static double GetPalmSize(HandLandmarkResult hand)
    {
        return Vector2.Distance(hand.Landmarks2D[0], hand.Landmarks2D[9]);
    }

    /// <summary>
    /// A followed hand with its own filters.
    /// </summary>
    private sealed class HandTrack
    {
        private readonly (OneEuroFilter X, OneEuroFilter Y, OneEuroFilter Z)[] _filters;

        public HandTrack(double minCutoff, double beta)
        {
            _filters = new (OneEuroFilter, OneEuroFilter, OneEuroFilter)[21];
            for (int i = 0; i < _filters.Length; i++)
            {
                _filters[i] = (
                    new OneEuroFilter(freq: 30, minCutoff: minCutoff, beta: beta),
                    new OneEuroFilter(freq: 30, minCutoff: minCutoff, beta: beta),
                    new OneEuroFilter(freq: 30, minCutoff: minCutoff, beta: beta));
            }
        }

        public bool IsActive { get; set; }

        public TimeSpan LastSeen { get; private set; }

        public long LastFrame { get; private set; }

        public Vector2 Center { get; private set; }

        public double PalmSize { get; private set; }

        public string Side { get; private set; } = string.Empty;

        public TrackedHand Hand { get; } = new();

        public void Start(int id)
        {
            IsActive = true;
            Hand.Id = id;

            foreach ((OneEuroFilter x, OneEuroFilter y, OneEuroFilter z) in _filters)
            {
                x.Reset();
                y.Reset();
                z.Reset();
            }
        }

        public void Update(HandLandmarkResult detection, TimeSpan now, long frame, bool smooth)
        {
            LastSeen = now;
            LastFrame = frame;
            Center = GetCenter(detection);
            PalmSize = GetPalmSize(detection);
            Side = detection.Handedness;
            Hand.RawResult = detection;

            for (int i = 0; i < _filters.Length; i++)
            {
                Vector3 point = detection.Landmarks[i];
                if (smooth)
                {
                    point = new Vector3(
                        (float)_filters[i].X.Filter(point.X, now.TotalSeconds),
                        (float)_filters[i].Y.Filter(point.Y, now.TotalSeconds),
                        (float)_filters[i].Z.Filter(point.Z, now.TotalSeconds));
                }

                Hand.SmoothedLandmarks2D[i] = new Vector2(point.X, point.Y);
                Hand.SmoothedLandmarks3D[i] = point;
            }
        }
    }
}
