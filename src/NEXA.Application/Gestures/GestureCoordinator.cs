using System;
using System.Collections.Generic;
using System.Linq;
using NEXA.Domain.Abstractions;
using Serilog;

namespace NEXA.Application.Gestures;

/// <summary>
/// Runs all gestures for a frame and makes sure that only one of them acts at a time.
/// <list type="bullet">
/// <item>The gestures run in a fixed order.</item>
/// <item>A gesture in progress blocks all others, except those with a higher priority.</item>
/// <item>Blocked gestures are told to stop, so they never continue with outdated values.</item>
/// <item>An error in one gesture does not affect the others. After repeated errors, that gesture is switched off.</item>
/// </list>
/// </summary>
public sealed class GestureCoordinator
{
    /// <summary>
    /// The number of consecutive frames with an error after which a gesture is switched off.
    /// </summary>
    public const int MaxFailedFrames = 3;

    private static readonly ILogger Logger = Log.ForContext<GestureCoordinator>();

    private readonly Entry[] _entries;
    private readonly IGestureArbitrator _arbitrator;

    /// <summary>
    /// Initializes a new instance of the <see cref="GestureCoordinator"/> class.
    /// </summary>
    /// <param name="gestures">All gestures, in the order in which they run.</param>
    /// <param name="arbitrator">Stores which gesture is in progress.</param>
    public GestureCoordinator(IEnumerable<IGestureController> gestures, IGestureArbitrator arbitrator)
    {
        _entries = gestures.Select(gesture => new Entry(gesture)).ToArray();
        _arbitrator = arbitrator;
    }

    /// <summary>
    /// Updates all gestures for the current frame.
    /// </summary>
    /// <param name="context">The hands and the face in the current frame.</param>
    public void Process(FrameContext context)
    {
        foreach (Entry entry in _entries)
        {
            entry.StartFrame();

            try
            {
                Update(entry.Gesture, context);
            }
            catch (Exception ex)
            {
                HandleError(entry, ex);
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
        if (!gesture.Enabled)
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
