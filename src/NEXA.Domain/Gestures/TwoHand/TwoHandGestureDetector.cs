using System;
using System.Collections.Generic;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures.TwoHand;

/// <summary>
/// Domain-level composite coordinator delegating two-hand Maximize, Minimize, Camera-Frame Screenshot, and Clap / Prayer Play/Pause gesture detection.
/// <para>
/// <b>What it is:</b> A multi-hand spatial gesture analyzer coordinating window sizing, screen capture, and media playback interactions.
/// </para>
/// </summary>
public class TwoHandGestureDetector
{
    /// <summary>
    /// Gets the internal state machine tracking timing, touch anchors, velocity queues, and framing rectangles.
    /// </summary>
    public TwoHandGestureState State { get; }

    /// <summary>
    /// Gets or sets a value indicating whether two-hand gesture detection is enabled.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Initializes a new instance of the <see cref="TwoHandGestureDetector"/> class.
    /// </summary>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    public TwoHandGestureDetector(TimeProvider? time = null)
    {
        State = new TwoHandGestureState(time ?? TimeProvider.System);
    }

    /// <summary>
    /// Notifies the detector that a fist-grab gesture was released, restarting the 3.0-second active window.
    /// </summary>
    public void NotifyFistReleased()
    {
        State.SinceFistRelease.Restart();
    }

    /// <summary>
    /// Evaluates tracked hands for the current frame to detect Play/Pause, Screenshot, Maximize, or Minimize gestures.
    /// </summary>
    /// <param name="hands">The list of active tracked hands.</param>
    /// <param name="inputSink">The output adapter holding the focused window.</param>
    /// <returns>The triggered action, or <c>null</c> if there was none.</returns>
    public TwoHandAction? Update(List<TrackedHand>? hands, IInputSink inputSink)
    {
        TwoHandAction? action = Detect(hands, inputSink);
        State.LastAction = action ?? State.LastAction;
        return action;
    }

    private TwoHandAction? Detect(List<TrackedHand>? hands, IInputSink inputSink)
    {
        if (!Enabled || hands == null || hands.Count != 2)
        {
            Suspend();
            return null;
        }

        TrackedHand hand1 = hands[0];
        TrackedHand hand2 = hands[1];

        double avgPalmSize = (hand1.PalmSize + hand2.PalmSize) / 2.0;

        // 1. Gesture: Clap / Prayer Play/Pause
        if (ClapPlayPauseDetector.Update(hand1, hand2, State, avgPalmSize))
        {
            ResetTouchState();
            State.DownwardHistory.Clear();
            return new PlayPauseAction();
        }

        // 2. Gesture: Camera-Frame Screenshot (Dual "L" Hands + 2.0s Hold)
        if (CameraFrameScreenshotDetector.Update(hand1, hand2, State, avgPalmSize))
        {
            ResetTouchState();
            State.DownwardHistory.Clear();
            return new ScreenshotAction();
        }

        // Gating for window actions (Maximize / Minimize)
        if (!State.IsWindowActive || State.InCooldown)
        {
            ResetTouchState();
            State.DownwardHistory.Clear();
            return null;
        }

        if (inputSink.LastFocusedWindow is not { } window)
        {
            return null;
        }

        // 3. Gesture: Maximize (Touch -> Horizontal Expansion Apart)
        if (TwoHandMaximizeDetector.Update(hand1, hand2, State, avgPalmSize))
        {
            State.DownwardHistory.Clear();
            return new MaximizeAction(window);
        }

        // 4. Gesture: Minimize (Dual Synchronous Fast Downward Swipe)
        if (TwoHandMinimizeDetector.Update(hand1, hand2, State, avgPalmSize))
        {
            ResetTouchState();
            return new MinimizeAction(window);
        }

        return null;
    }

    /// <summary>
    /// Discards all gestures in progress. The cooldowns and the 3.0-second window after a fist release keep running.
    /// </summary>
    public void Suspend()
    {
        State.IsCameraFrameActive = false;
        CameraFrameScreenshotDetector.ResetHold(State);
        State.ConsecutiveClapFrames = 0;
        ResetTouchState();
        State.DownwardHistory.Clear();
    }

    /// <summary>
    /// Resets active index-touch tracking metrics.
    /// </summary>
    public void ResetTouchState()
    {
        TwoHandMaximizeDetector.ResetTouchState(State);
    }
}
