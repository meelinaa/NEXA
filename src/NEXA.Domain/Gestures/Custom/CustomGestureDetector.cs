using System;
using System.Collections.Generic;
using System.Linq;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures.Custom;

/// <summary>
/// Recognizes the own gestures of the user, and records new ones.
/// <para>
/// <b>NEXA first:</b> A shape that a gesture of NEXA uses never counts as an own gesture, so an own gesture can never
/// trigger together with one of NEXA. A shape must be held for <see cref="HoldTime"/>, and it triggers once.
/// </para>
/// </summary>
/// <param name="time">The source of the time.</param>
public sealed class CustomGestureDetector(TimeProvider time)
{
    /// <summary>
    /// How long a shape must be held.
    /// </summary>
    public static readonly TimeSpan HoldTime = TimeSpan.FromMilliseconds(400);

    private readonly GestureTimer _hold = new(time);
    private readonly List<TrackedHand> _recorded = [];
    private int? _held;
    private bool _waitsForRelease;

    /// <summary>
    /// Gets or sets the templates of the own gestures.
    /// </summary>
    public IReadOnlyList<HandTemplate> Templates { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the own gestures work.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets a value indicating whether a new gesture is being recorded.
    /// </summary>
    public bool IsRecording { get; private set; }

    /// <summary>
    /// Gets how many frames of the new gesture have been recorded.
    /// </summary>
    public int RecordedFrames => _recorded.Count;

    /// <summary>
    /// Gets the index of the template that is held now, or <c>null</c>.
    /// </summary>
    public int? HeldTemplate => _held;

    /// <summary>
    /// Gets how far the hold has progressed, from 0 to 1.
    /// </summary>
    public float Progress => _held != null && !_waitsForRelease ? (float)Math.Min(1.0, _hold.Elapsed / HoldTime) : 0f;

    /// <summary>
    /// Starts recording a new gesture. The next frames with a hand become its template.
    /// </summary>
    public void StartRecording()
    {
        IsRecording = true;
        _recorded.Clear();
    }

    /// <summary>
    /// Updates the recording or the recognition with the hand of the current frame.
    /// </summary>
    /// <param name="hand">The primary hand, or <c>null</c> if there is none.</param>
    /// <returns>What happened in this frame.</returns>
    public CustomGestureEvent Update(TrackedHand? hand)
    {
        return IsRecording ? Record(hand) : Recognize(hand);
    }

    /// <summary>
    /// Forgets a hold that has not been completed. A recording goes on.
    /// </summary>
    public void Suspend()
    {
        _held = null;
        _hold.Reset();
    }

    private CustomGestureEvent Record(TrackedHand? hand)
    {
        if (hand == null)
        {
            return new CustomGestureEvent.None();
        }

        // A shape of NEXA is rejected at once, so the user can try another one
        if (HandTemplate.GetConflict(hand) is { } conflict)
        {
            IsRecording = false;
            return new CustomGestureEvent.Rejected(conflict);
        }

        _recorded.Add(hand);
        if (_recorded.Count < HandTemplate.FramesToRecord)
        {
            return new CustomGestureEvent.None();
        }

        IsRecording = false;
        HandTemplate template = HandTemplate.FromHands(_recorded);
        HandTemplate? similar = Templates.FirstOrDefault(other => other.DistanceTo(template) < HandTemplate.MinDistanceBetween);
        return similar != null
            ? new CustomGestureEvent.Rejected("This shape is too similar to an own gesture you already have")
            : new CustomGestureEvent.Recorded(template);
    }

    private CustomGestureEvent Recognize(TrackedHand? hand)
    {
        int? match = Enabled && hand != null && HandTemplate.GetConflict(hand) == null ? FindTemplate(hand) : null;
        if (match == null)
        {
            _held = null;
            _hold.Reset();
            _waitsForRelease = false;
            return new CustomGestureEvent.None();
        }

        if (match != _held)
        {
            _held = match;
            _waitsForRelease = false;
            _hold.Restart();
        }

        if (_waitsForRelease || _hold.IsWithin(HoldTime))
        {
            return new CustomGestureEvent.None();
        }

        _waitsForRelease = true;
        return new CustomGestureEvent.Triggered(match.Value);
    }

    private int? FindTemplate(TrackedHand hand)
    {
        int? best = null;
        double bestDistance = HandTemplate.MatchDistance;
        for (int i = 0; i < Templates.Count; i++)
        {
            double distance = Templates[i].DistanceTo(hand);
            if (distance < bestDistance)
            {
                best = i;
                bestDistance = distance;
            }
        }

        return best;
    }
}

/// <summary>
/// What happened with the own gestures in a frame. Only these four types exist.
/// </summary>
public closed record CustomGestureEvent
{
    /// <summary>Nothing happened.</summary>
    public sealed record None : CustomGestureEvent;

    /// <summary>An own gesture was held long enough.</summary>
    /// <param name="Index">The index of its template.</param>
    public sealed record Triggered(int Index) : CustomGestureEvent;

    /// <summary>A new gesture was recorded.</summary>
    /// <param name="Template">Its template.</param>
    public sealed record Recorded(HandTemplate Template) : CustomGestureEvent;

    /// <summary>A new gesture was not accepted.</summary>
    /// <param name="Reason">Why not.</param>
    public sealed record Rejected(string Reason) : CustomGestureEvent;
}
