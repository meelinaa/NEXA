using System;
using System.Collections.Generic;
using System.Linq;
using NEXA.Application.Abstractions;
using NEXA.Application.Profiles;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.Wake;
using NEXA.Domain.Timing;
using Serilog;

namespace NEXA.Application.Gestures;

/// <summary>
/// Runs all gestures for a frame and makes sure that only one of them acts at a time.
/// <list type="bullet">
/// <item>The gestures run in a fixed order.</item>
/// <item>A gesture in progress blocks all others, except those with a higher priority.</item>
/// <item>Blocked gestures are told to stop, so they never continue with outdated values.</item>
/// <item>After a gap in the video, all gestures start over.</item>
/// <item>During an emergency stop, no gesture acts.</item>
/// <item>An error in one gesture does not affect the others. After repeated errors, that gesture is switched off.</item>
/// </list>
/// </summary>
public sealed class GestureCoordinator
{
    /// <summary>
    /// The number of consecutive frames with an error after which a gesture is switched off.
    /// </summary>
    public const int MaxFailedFrames = 3;

    /// <summary>
    /// The longest time between two frames. After a longer gap, all gestures start over.
    /// </summary>
    public static readonly TimeSpan MaxFrameGap = TimeSpan.FromMilliseconds(500);

    private static readonly ILogger Logger = Log.ForContext<GestureCoordinator>();

    private readonly Entry[] _entries;
    private readonly IGestureArbitrator _arbitrator;
    private readonly EmergencyStop _emergencyStop;
    private readonly GestureTimer _sinceLastFrame;
    private readonly WakeDetector? _wake;
    private readonly ProfileSelector? _profiles;

    /// <summary>
    /// Initializes a new instance of the <see cref="GestureCoordinator"/> class.
    /// </summary>
    /// <param name="gestures">All gestures, in the order in which they run.</param>
    /// <param name="arbitrator">Stores which gesture is in progress.</param>
    /// <param name="emergencyStop">Stops all gestures.</param>
    /// <param name="time">The source of the time.</param>
    /// <param name="wake">Optional wake gesture. Without it, the gestures always work.</param>
    /// <param name="profiles">Optional profiles, which switch gestures off for certain programs.</param>
    public GestureCoordinator(
        IEnumerable<IGestureController> gestures,
        IGestureArbitrator arbitrator,
        EmergencyStop emergencyStop,
        TimeProvider time,
        WakeDetector? wake = null,
        ProfileSelector? profiles = null)
    {
        _entries = gestures.Select(gesture => new Entry(gesture)).ToArray();
        _arbitrator = arbitrator;
        _emergencyStop = emergencyStop;
        _sinceLastFrame = new GestureTimer(time);
        _wake = wake;
        _profiles = profiles;
    }

    /// <summary>
    /// Updates all gestures for the current frame.
    /// </summary>
    /// <param name="context">The hands and the face in the current frame.</param>
    public void Process(FrameContext context)
    {
        // Holding a hand still is measured by time. Without this check, the time without frames would count too.
        bool hasGap = _sinceLastFrame.Elapsed > MaxFrameGap;
        _sinceLastFrame.Restart();

        // While NEXA sleeps, all gestures stop. Waking up starts them over, so the wake gesture itself triggers nothing.
        WakeChange change = _wake?.Update(context.TrackedHands) ?? WakeChange.None;
        bool isAsleep = _wake is { IsAwake: false } || change == WakeChange.WokeUp;
        if (change != WakeChange.None)
        {
            Logger.Information(change == WakeChange.WokeUp ? "NEXA is awake" : "NEXA is asleep");
        }

        // The program in front decides which gestures work, but only while no gesture is in progress
        _profiles?.Update(_arbitrator.ActiveGesture == null);

        foreach (Entry entry in _entries)
        {
            entry.StartFrame();

            try
            {
                bool sleeps = isAsleep && !entry.Gesture.WorksWhileAsleep;
                bool isOff = _profiles?.Current.Off.Contains(entry.Gesture.Name) == true;
                if (hasGap || sleeps || isOff)
                {
                    Stop(entry.Gesture);
                }

                if (!sleeps && !isOff)
                {
                    Update(entry.Gesture, context);
                }
            }
            catch (Exception ex)
            {
                HandleError(entry, ex);
            }
        }
    }

    /// <summary>
    /// Stops all gestures, for example when NEXA ends or the camera sends no images. Pressed buttons are released.
    /// </summary>
    public void StopAll()
    {
        foreach (Entry entry in _entries)
        {
            try
            {
                Stop(entry.Gesture);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "The gesture {Gesture} could not be stopped", entry.Gesture.Name);
            }
        }
    }

    /// <summary>
    /// Draws the feedback of all gestures onto the current frame.
    /// </summary>
    /// <param name="context">The current frame.</param>
    public void Render(FrameContext context)
    {
        foreach (Entry entry in _entries)
        {
            try
            {
                entry.Gesture.Render(context);
            }
            catch (Exception ex)
            {
                HandleError(entry, ex);
            }
        }
    }

    private void Update(IGestureController gesture, FrameContext context)
    {
        // The stop can be activated at any time, so it is checked again before every gesture
        if (!gesture.Enabled || _emergencyStop.IsActive)
        {
            Stop(gesture);
            return;
        }

        if (!_arbitrator.CanExecute(gesture.Name, gesture.Priority))
        {
            gesture.Suspend();
            return;
        }

        gesture.Process(context);

        if (gesture.IsEngaged)
        {
            _arbitrator.TryAcquire(gesture.Name, gesture.Priority);
        }
        else
        {
            _arbitrator.Release(gesture.Name);
        }
    }

    private void Stop(IGestureController gesture)
    {
        // Release first, so that a gesture that cannot be stopped does not block the others.
        _arbitrator.Release(gesture.Name);
        gesture.Suspend();
    }

    private void HandleError(Entry entry, Exception error)
    {
        entry.RecordFailure();
        Logger.Error(error, "The gesture {Gesture} failed ({Count} of {Max})", entry.Gesture.Name, entry.FailedFrames, MaxFailedFrames);

        if (entry.FailedFrames >= MaxFailedFrames)
        {
            entry.Gesture.Enabled = false;
            Logger.Error("The gesture {Gesture} was switched off. Use its key to switch it on again.", entry.Gesture.Name);
        }

        try
        {
            Stop(entry.Gesture);
        }
        catch (Exception stopError)
        {
            Logger.Error(stopError, "The gesture {Gesture} could not be stopped", entry.Gesture.Name);
        }
    }

    /// <summary>
    /// A gesture together with the number of frames in a row in which it failed.
    /// </summary>
    private sealed class Entry(IGestureController gesture)
    {
        private bool _failedInThisFrame;

        public IGestureController Gesture { get; } = gesture;

        public int FailedFrames { get; private set; }

        public void StartFrame()
        {
            if (!_failedInThisFrame)
            {
                FailedFrames = 0;
            }

            _failedInThisFrame = false;
        }

        // Updating and drawing can both fail in the same frame, but the frame only counts once.
        public void RecordFailure()
        {
            if (!_failedInThisFrame)
            {
                _failedInThisFrame = true;
                FailedFrames++;
            }
        }
    }
}
