using System;
using System.Collections.Generic;
using System.Numerics;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures.Wake;

/// <summary>
/// Decides whether NEXA is awake. While it sleeps, no gesture works. An open hand that is held still wakes it, and
/// it falls asleep again when no hand has been visible for a while.
/// <para>
/// <b>Why:</b> On the way to a gesture, or while someone talks with their hands, NEXA could recognize a gesture by
/// mistake. Waking it first makes this much less likely.
/// </para>
/// </summary>
public sealed class WakeDetector
{
    private readonly GestureTimer _hold;
    private readonly GestureTimer _sinceLastHand;
    private Vector2 _holdStart;
    private int _holdHand;

    /// <summary>
    /// Initializes a new instance of the <see cref="WakeDetector"/> class. NEXA starts asleep.
    /// </summary>
    /// <param name="time">The source of the time.</param>
    /// <param name="holdDuration">How long the open hand must be held still.</param>
    /// <param name="sleepAfter">How long NEXA stays awake without a visible hand.</param>
    public WakeDetector(TimeProvider time, TimeSpan holdDuration, TimeSpan sleepAfter)
    {
        _hold = new GestureTimer(time);
        _sinceLastHand = new GestureTimer(time);
        HoldDuration = holdDuration;
        SleepAfter = sleepAfter;
    }

    /// <summary>
    /// The largest movement of a still hand, in palm sizes.
    /// </summary>
    public const double MaxMovement = 0.25;

    /// <summary>
    /// Gets how long the open hand must be held still.
    /// </summary>
    public TimeSpan HoldDuration { get; }

    /// <summary>
    /// Gets how long NEXA stays awake without a visible hand.
    /// </summary>
    public TimeSpan SleepAfter { get; }

    /// <summary>
    /// Gets a value indicating whether the gestures work.
    /// </summary>
    public bool IsAwake { get; private set; }

    /// <summary>
    /// Gets the center of the hand that is waking NEXA, or <c>null</c> if no hand is held still.
    /// </summary>
    public Vector2? HoldPosition => _hold.IsRunning ? _holdStart : null;

    /// <summary>
    /// Gets how far the hand has been held, from 0 to 1.
    /// </summary>
    public float Progress => _hold.IsRunning ? (float)Math.Min(1.0, _hold.Elapsed / HoldDuration) : 0f;

    /// <summary>
    /// Updates the state with the hands of the current frame.
    /// </summary>
    /// <param name="hands">The visible hands.</param>
    /// <returns>What has changed in this frame.</returns>
    public WakeChange Update(IReadOnlyList<TrackedHand> hands)
    {
        if (IsAwake)
        {
            if (hands.Count > 0 || !_sinceLastHand.IsRunning)
            {
                _sinceLastHand.Restart();
                return WakeChange.None;
            }

            if (_sinceLastHand.Elapsed < SleepAfter)
            {
                return WakeChange.None;
            }

            Sleep();
            return WakeChange.FellAsleep;
        }

        TrackedHand? hand = FindOpenHand(hands);
        if (hand == null)
        {
            _hold.Reset();
            return WakeChange.None;
        }

        // A new hand or a movement starts the hold again
        if (!_hold.IsRunning || hand.Id != _holdHand || Vector2.Distance(hand.PalmCenter, _holdStart) > MaxMovement * hand.PalmSize)
        {
            _hold.Restart();
            _holdStart = hand.PalmCenter;
            _holdHand = hand.Id;
            return WakeChange.None;
        }

        if (_hold.Elapsed < HoldDuration)
        {
            return WakeChange.None;
        }

        IsAwake = true;
        _hold.Reset();
        _sinceLastHand.Restart();
        return WakeChange.WokeUp;
    }

    /// <summary>
    /// Lets NEXA sleep at once.
    /// </summary>
    public void Sleep()
    {
        IsAwake = false;
        _hold.Reset();
        _sinceLastHand.Reset();
    }

    // The same rule for an open hand as for the other gestures. The primary hand counts first.
    private static TrackedHand? FindOpenHand(IReadOnlyList<TrackedHand> hands)
    {
        TrackedHand? found = null;
        foreach (TrackedHand hand in hands)
        {
            if (HandShape.Of(hand).IsOpen && (found == null || hand.IsPrimary))
            {
                found = hand;
            }
        }

        return found;
    }
}

/// <summary>
/// What the wake detector has changed in a frame.
/// </summary>
public enum WakeChange
{
    /// <summary>
    /// Nothing has changed.
    /// </summary>
    None,

    /// <summary>
    /// An open hand was held still, so the gestures work now.
    /// </summary>
    WokeUp,

    /// <summary>
    /// No hand was visible for a while, so the gestures do not work anymore.
    /// </summary>
    FellAsleep
}
