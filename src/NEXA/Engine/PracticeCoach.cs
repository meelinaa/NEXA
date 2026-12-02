using System;
using System.Collections.Generic;
using System.Linq;
using NEXA.Application.Abstractions;
using NEXA.Application.Practice;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.Desktop;
using NEXA.Domain.Gestures.Media;
using NEXA.Domain.Gestures.Mouse;
using NEXA.Domain.Gestures.Zoom;
using NEXA.Domain.Practice;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Hand;
using NEXA.Presentation.Gestures.Desktop;
using NEXA.Presentation.Gestures.Media;
using NEXA.Presentation.Gestures.Zoom;
using NEXA.Presentation.Overlays;
using OpenCvSharp;

namespace NEXA.Engine;

/// <summary>
/// The practice: it goes through the gestures step by step and says why a gesture does not work yet.
/// <para>
/// <b>Real rules:</b> The hints use the rules and the measurements of the real detectors, so they always fit. During
/// the practice, the actions are only counted and not sent to Windows. The results stay on the PC of the user.
/// </para>
/// </summary>
public sealed class PracticeCoach
{
    /// <summary>
    /// How long the success of an exercise is shown before the next one starts.
    /// </summary>
    public static readonly TimeSpan DoneTime = TimeSpan.FromMilliseconds(1500);

    private readonly NexaControllerBundle _controllers;
    private readonly PracticeInputSink? _sink;
    private readonly IPracticeStore _store;
    private readonly GestureTimer _sinceStart;
    private readonly GestureTimer _sinceDone;
    private readonly List<Exercise> _exercises;
    private PracticeResults _results = PracticeResults.Empty();

    /// <summary>
    /// Initializes a new instance of the <see cref="PracticeCoach"/> class.
    /// </summary>
    /// <param name="controllers">All gestures.</param>
    /// <param name="inputSink">The output to Windows. Only a practice output can hold back the actions.</param>
    /// <param name="store">Keeps the results.</param>
    /// <param name="time">The source of the time.</param>
    public PracticeCoach(NexaControllerBundle controllers, IInputSink inputSink, IPracticeStore store, TimeProvider time)
    {
        _controllers = controllers;
        _sink = inputSink as PracticeInputSink;
        _store = store;
        _sinceStart = new GestureTimer(time);
        _sinceDone = new GestureTimer(time);
        _exercises = CreateExercises();
    }

    /// <summary>
    /// Gets a value indicating whether the practice is running.
    /// </summary>
    public bool IsActive { get; private set; }

    /// <summary>
    /// Gets the number of the current exercise, starting at 0.
    /// </summary>
    public int Index { get; private set; }

    /// <summary>
    /// Gets the names of all exercises.
    /// </summary>
    public IEnumerable<string> Exercises => _exercises.Select(exercise => exercise.Title);

    /// <summary>
    /// Gets the hint for the current frame.
    /// </summary>
    public PracticeHint Hint { get; private set; } = new ShowHandHint();

    /// <summary>
    /// Gets the results of all practices so far.
    /// </summary>
    public PracticeResults Results => _results;

    /// <summary>
    /// Starts the practice with the first exercise, or ends it.
    /// </summary>
    public void Toggle()
    {
        IsActive = !IsActive;
        if (IsActive)
        {
            _results = _store.Load();
            Index = 0;
            StartExercise();
        }
        else
        {
            Stop();
        }
    }

    /// <summary>
    /// Checks the current exercise with the hands of the current frame, after the gestures have run.
    /// </summary>
    /// <param name="context">The current frame.</param>
    public void Update(FrameContext context)
    {
        if (!IsActive)
        {
            return;
        }

        if (_sinceDone.IsRunning)
        {
            if (!_sinceDone.IsWithin(DoneTime))
            {
                Next();
            }

            return;
        }

        Exercise exercise = _exercises[Index];
        if (exercise.IsDone(_sink?.Actions ?? []))
        {
            Hint = new DoneHint();
            _results.Add(exercise.Title, (long)_sinceStart.Elapsed.TotalMilliseconds);
            _store.Save(_results);
            _sinceDone.Restart();
            return;
        }

        Hint = exercise.GetHint(context);
    }

    /// <summary>
    /// Draws the exercise at the bottom of the camera image.
    /// </summary>
    /// <param name="frame">The camera image.</param>
    public void Render(Mat frame)
    {
        if (IsActive)
        {
            Exercise exercise = _exercises[Index];
            PracticeRenderer.Render(frame, Index + 1, _exercises.Count, exercise.Title, exercise.Instruction, Hint);
        }
    }

    private void Next()
    {
        _sinceDone.Reset();
        Index++;
        if (Index < _exercises.Count)
        {
            StartExercise();
            return;
        }

        Stop();
    }

    private void StartExercise()
    {
        _sink?.ClearActions();
        _sink?.IsPracticing = true;
        _sinceStart.Restart();
        Hint = new ShowHandHint();
    }

    private void Stop()
    {
        IsActive = false;
        _sinceDone.Reset();
        _sink?.IsPracticing = false;
        _sink?.ClearActions();
    }

    private List<Exercise> CreateExercises()
    {
        return
        [
            new Exercise(
                "Click by resting",
                "Point with the index finger and hold the pointer still",
                actions => actions.Contains(nameof(IInputSink.Click)),
                context => GetRestHint(context.PrimaryHand)),
            new Exercise(
                "Click with a pinch",
                "Point, then touch the thumb and the index finger briefly",
                actions => actions.Contains(nameof(IInputSink.Click)) &&
                           _controllers.Mouse.Buttons.LastAction is MouseButtonAction.Click or MouseButtonAction.DoubleClick,
                context => context.PrimaryHand is not { } hand ? new ShowHandHint()
                    : PointerActivation.IsPointingPose(hand) ? new ChangePoseHint("touch the thumb and the index finger briefly")
                    : new ChangePoseHint("point with the index finger")),
            new Exercise(
                "Switch the desktop",
                "Swipe three fingers quickly to the side",
                actions => actions.Contains(nameof(IInputSink.SwitchDesktop)),
                context => GetSwipeHint(context.PrimaryHand)),
            new Exercise(
                "Next title",
                "Make a fist and point the thumb to the right",
                actions => actions.Contains(nameof(IInputSink.SkipTrack)),
                context => GetTitleHint(context.PrimaryHand)),
            new Exercise(
                "Zoom",
                "Pinch with both hands and move them apart",
                actions => actions.Contains(nameof(IInputSink.Zoom)),
                GetZoomHint),
            new Exercise(
                "Volume",
                "Make an L with the right hand and turn it like a knob",
                _ => Math.Abs(_controllers.Volume.State.AngleDelta) >= 20,
                context => context.PrimaryHand is not { } hand ? new ShowHandHint()
                    : hand.Gesture != HandGesture.L ? new ChangePoseHint("L: thumb and index finger extended")
                    : new MoveFurtherHint(Math.Abs(_controllers.Volume.State.AngleDelta) / 20.0))
        ];
    }

    private PracticeHint GetRestHint(TrackedHand? hand)
    {
        if (hand == null)
        {
            return new ShowHandHint();
        }

        return PointerActivation.IsPointingPose(hand)
            ? new HoldStillHint(_controllers.Mouse.DwellState.HoverProgress)
            : new ChangePoseHint("point with the index finger");
    }

    private PracticeHint GetSwipeHint(TrackedHand? hand)
    {
        if (hand == null)
        {
            return new ShowHandHint();
        }

        if (!DesktopSwipeDetector.HasThreeFingers(hand))
        {
            return new ChangePoseHint("three fingers: index, middle and ring finger");
        }

        DesktopSwipeDetector detector = _controllers.ExtraGestures.OfType<DesktopSwitchController>().Single().Detector;
        System.Numerics.Vector2 movement = detector.Movement;
        return Math.Abs(movement.Y) > DesktopSwipeDetector.MaxVerticalDrift
            ? new StayLevelHint()
            : new MoveFurtherHint(Math.Min(1.0, Math.Abs(movement.X) / DesktopSwipeDetector.MinSwipeDistance));
    }

    private PracticeHint GetTitleHint(TrackedHand? hand)
    {
        if (hand == null)
        {
            return new ShowHandHint();
        }

        TrackSkipDetector detector = _controllers.ExtraGestures.OfType<TrackSkipController>().Single().Detector;
        return TrackSkipDetector.GetThumbDirection(hand) == null
            ? new ChangePoseHint("fist with the thumb to the side")
            : new HoldStillHint(detector.Progress);
    }

    private PracticeHint GetZoomHint(FrameContext context)
    {
        if (context.TrackedHands.Count < 2)
        {
            return context.TrackedHands.Count == 0 ? new ShowHandHint() : new ShowBothHandsHint();
        }

        PinchZoomDetector detector = _controllers.ExtraGestures.OfType<PinchZoomController>().Single().Detector;
        return !detector.IsPinching ? new ChangePoseHint("pinch with both hands")
            : !detector.IsZooming ? new HoldStillHint(0.5)
            : new MoveFurtherHint(0.5);
    }

    private sealed record Exercise(
        string Title,
        string Instruction,
        Func<IReadOnlyList<string>, bool> IsDone,
        Func<FrameContext, PracticeHint> GetHint);
}
