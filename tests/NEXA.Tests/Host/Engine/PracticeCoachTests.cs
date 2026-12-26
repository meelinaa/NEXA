using System;
using System.Collections.Generic;
using System.Linq;
using NEXA.Application.Abstractions;
using NEXA.Application.Practice;
using NEXA.Domain.Practice;
using NEXA.Engine;
using NEXA.Presentation.Overlays;
using NEXA.Tests.Fakes;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Host.Engine;

/// <summary>
/// Tests the practice: its hints come from the real detectors, and following them leads to the goal.
/// </summary>
public sealed class PracticeCoachTests : IDisposable
{
    private readonly GestureSimulator _simulator = new();
    private readonly PracticeCoach _coach;
    private readonly Mat _frame = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));

    public PracticeCoachTests()
    {
        _coach = _simulator.Coach;
    }

    public void Dispose()
    {
        _frame.Dispose();
        _simulator.Dispose();
    }

    [Fact]
    public void ThePractice_GoesThroughAllExercises_AndKeepsTheResults()
    {
        _coach.Toggle();
        DoAllExercises();

        Assert.False(_coach.IsActive);
        Assert.Equal(_coach.Exercises.Order(), _coach.Results.Exercises.Keys.Order());
        Assert.All(_coach.Results.Exercises.Values, result => Assert.Equal(1, result.Successes));
    }

    // At the first start, only the basic gestures are on. Each exercise switches its gesture on while it runs.
    [Fact]
    public void WithOnlyTheBasics_EveryExerciseWorks_AndItsGestureIsSwitchedOffAgain()
    {
        FunctionSwitches switches = _simulator.Get<FunctionSwitches>();
        switches.ApplySaved();
        Dictionary<string, bool> before = switches.All.ToDictionary(function => function.Id, function => function.IsOn());

        _coach.Toggle();
        DoAllExercises();

        Assert.False(before["PinchZoom"]);
        Assert.All(_coach.Results.Exercises.Values, result => Assert.Equal(1, result.Successes));
        Assert.Equal(before, switches.All.ToDictionary(function => function.Id, function => function.IsOn()));
    }

    private void DoAllExercises()
    {
        Run(1.3, HandPoses.Create(HandPose.Pointing, 600)); // Click by resting
        Finish();
        Run(0.4, HandPoses.Create(HandPose.Pointing, 620));
        Run(0.12, HandPoses.Create(HandPose.PointingPinch, 620)); // Click with a pinch
        Run(0.2, HandPoses.Create(HandPose.Pointing, 620));
        Finish();
        Run(0.4, HandPoses.Create(HandPose.ThreeFingers, 700)); // Switch the desktop
        Swipe(HandPose.ThreeFingers, 700, -30f);
        Finish();
        Run(0.6, HandPoses.Create(HandPose.ThumbsUp, rotation: 90)); // Next title
        Finish();
        Run(0.4, HandPoses.Create(HandPose.Pinch, 500), HandPoses.Create(HandPose.Pinch, 800)); // Zoom
        Run(0.1, HandPoses.Create(HandPose.Pinch, 400), HandPoses.Create(HandPose.Pinch, 900));
        Finish();
        for (int i = 0; i < 30; i++) // Volume
        {
            Run(0.03, HandPoses.Create(HandPose.L, rotation: i));
        }

        Finish();
    }

    // The results of earlier practices are kept and counted further
    [Fact]
    public void TheResults_AreAddedToTheEarlierOnes()
    {
        _simulator.PracticeStore.Results = PracticeResults.Empty();
        _simulator.PracticeStore.Results.Add("Click by resting", 900);
        _simulator.PracticeStore.Results.Add("Click by resting", 900);
        int saved = _simulator.PracticeStore.SaveCount;

        _coach.Toggle();
        Run(1.3, HandPoses.Create(HandPose.Pointing, 600));

        Assert.Equal(3, _simulator.PracticeStore.Results.Exercises["Click by resting"].Successes);
        Assert.Equal(saved + 1, _simulator.PracticeStore.SaveCount);
    }

    [Fact]
    public void TheBestTime_IsKept()
    {
        PracticeResults results = PracticeResults.Empty();

        results.Add("Zoom", 800);
        results.Add("Zoom", 500);
        results.Add("Zoom", 700);

        Assert.Equal(new ExerciseResult(3, 500), results.Exercises["Zoom"]);
    }

    // Actions from before the practice do not count
    [Fact]
    public void EachExercise_StartsWithoutActions()
    {
        _simulator.Practice.IsPracticing = true;
        _simulator.Practice.SwitchDesktop(true);
        _simulator.Practice.IsPracticing = false;

        _coach.Toggle();

        Assert.Empty(_simulator.Practice.Actions);
    }

    // A click by resting is no click with a pinch
    [Fact]
    public void TheClickWithAPinch_NeedsAPinch()
    {
        _coach.Toggle();
        Run(1.3, HandPoses.Create(HandPose.Pointing, 600));
        Finish();

        Run(0.5, HandPoses.Create(HandPose.Pointing, 800));
        Run(1.5, HandPoses.Create(HandPose.Pointing, 800));

        Assert.Contains("Click", _simulator.Practice.Actions);
        Assert.Equal(1, _coach.Index);
        Assert.IsNotType<DoneHint>(_coach.Hint);
    }

    [Fact]
    public void ASwipeThatGoesUp_GetsAHintToStayLevel()
    {
        _coach.Toggle();
        Run(1.3, HandPoses.Create(HandPose.Pointing, 600));
        Finish();
        Run(0.4, HandPoses.Create(HandPose.Pointing, 620));
        Run(0.12, HandPoses.Create(HandPose.PointingPinch, 620));
        Run(0.2, HandPoses.Create(HandPose.Pointing, 620));
        Finish();

        for (int i = 0; i < 6; i++)
        {
            Run(0.03, HandPoses.Create(HandPose.ThreeFingers, 700 - 5 * i, 400 - 15 * i));
        }

        Assert.IsType<StayLevelHint>(_coach.Hint);
    }

    [Fact]
    public void ADamagedFile_StartsTheResultsAgain()
    {
        string folder = System.IO.Directory.CreateTempSubdirectory("nexa-practice-").FullName;
        try
        {
            string path = System.IO.Path.Combine(folder, "practice.json");
            System.IO.File.WriteAllText(path, "{ broken");
            NEXA.Infrastructure.Practice.JsonPracticeStore store = new(path);

            Assert.Empty(store.Load().Exercises);

            PracticeResults results = PracticeResults.Empty();
            results.Add("Zoom", 1234);
            store.Save(results);
            Assert.Equal(new ExerciseResult(1, 1234), store.Load().Exercises["Zoom"]);
        }
        finally
        {
            System.IO.Directory.Delete(folder, recursive: true);
        }
    }

    // During the practice, nothing really happens in Windows. Only the pointer moves.
    [Fact]
    public void DuringThePractice_TheActionsAreOnlyCounted()
    {
        _coach.Toggle();
        Run(1.3, HandPoses.Create(HandPose.Pointing, 600));

        Assert.Equal(0, _simulator.Input.ClickCount);
        Assert.True(_simulator.Input.CursorMoveCount > 10);
        Assert.Contains("Click", _simulator.Practice.Actions);
        Assert.IsType<DoneHint>(_coach.Hint);

        _coach.Toggle();
        Assert.False(_simulator.Practice.IsPracticing);
        Assert.Empty(_simulator.Practice.Actions);
    }

    // A simulated learner only follows the hints, and reaches the goal of the swipe
    [Fact]
    public void FollowingTheHints_LeadsToTheGoal()
    {
        _coach.Toggle();
        Run(1.3, HandPoses.Create(HandPose.Pointing, 600));
        Finish();
        Run(0.4, HandPoses.Create(HandPose.Pointing, 620));
        Run(0.12, HandPoses.Create(HandPose.PointingPinch, 620));
        Run(0.2, HandPoses.Create(HandPose.Pointing, 620));
        Finish();
        Assert.Equal(2, _coach.Index);

        HandPose pose = HandPose.Open;
        float x = 900;
        float step = 4f;
        List<double> reached = [];
        for (int frame = 0; frame < 200 && _coach.Hint is not DoneHint; frame++)
        {
            switch (_coach.Hint)
            {
                case ShowHandHint:
                    break;
                case ChangePoseHint { Wanted: var wanted } when wanted.Contains("three fingers"):
                    pose = HandPose.ThreeFingers;
                    break;
                case MoveFurtherHint further:
                    reached.Add(further.Reached);
                    step *= 1.3f; // Move faster
                    break;
            }

            x -= pose == HandPose.ThreeFingers ? step : 0;
            Run(0.03, HandPoses.Create(pose, x));
        }

        Assert.IsType<DoneHint>(_coach.Hint);
        Assert.Empty(_simulator.Input.DesktopSwitches);
        Assert.True(reached.Count >= 2);
        Assert.True(reached[^1] > reached[0], "The hint did not lead closer to the goal");
    }

    [Fact]
    public void AHandInTheWrongShape_GetsAHintAboutTheShape()
    {
        _coach.Toggle();
        Run(0.1);
        Assert.IsType<ShowHandHint>(_coach.Hint);

        Run(0.1, HandPoses.Create(HandPose.Fist));
        Assert.Equal(new ChangePoseHint("point with the index finger"), _coach.Hint);

        Run(0.3, HandPoses.Create(HandPose.Pointing));
        HoldStillHint hold = Assert.IsType<HoldStillHint>(_coach.Hint);
        Assert.InRange(hold.Progress, 0.01, 0.99);
    }

    [Fact]
    public void ThePractice_IsShownAtTheBottomOfTheImage()
    {
        _coach.Render(_frame);
        Assert.Equal(0, Cv2.CountNonZero(_frame.CvtColor(ColorConversionCodes.BGR2GRAY)));

        _coach.Toggle();
        _coach.Render(_frame);

        using Mat bottom = new(_frame, new Rect(0, 620, 1280, 100));
        using Mat top = new(_frame, new Rect(0, 0, 1280, 600));
        Assert.True(Cv2.CountNonZero(bottom.CvtColor(ColorConversionCodes.BGR2GRAY)) > 1000);
        Assert.Equal(0, Cv2.CountNonZero(top.CvtColor(ColorConversionCodes.BGR2GRAY)));

        // The hint is in its own color in the last line
        using Mat hintLine = new(_frame, new Rect(0, 684, 1280, 22));
        using Mat hintPixels = new();
        Cv2.InRange(hintLine, new Scalar(60, 200, 235), new Scalar(100, 240, 255), hintPixels);
        Assert.True(Cv2.CountNonZero(hintPixels) > 50);
    }

    [Theory]
    [MemberData(nameof(AllHints))]
    public void EveryHint_HasAText(PracticeHint hint)
    {
        Assert.False(string.IsNullOrWhiteSpace(PracticeRenderer.GetText(hint)));
    }

    public static TheoryData<PracticeHint> AllHints() =>
    [
        new ShowHandHint(), new ChangePoseHint("L"), new MoveFurtherHint(0.5), new StayLevelHint(),
        new HoldStillHint(0.5), new ShowBothHandsHint(), new DoneHint()
    ];

    [Fact]
    public void OutsideThePractice_EverythingGoesToWindows()
    {
        PracticeInputSink sink = new(_simulator.Input);

        sink.Click();
        sink.SwitchDesktop(true);
        sink.PressLeftButton();

        Assert.Equal((1, 1, 1), (_simulator.Input.ClickCount, _simulator.Input.DesktopSwitches.Count, _simulator.Input.PressCount));
        Assert.Empty(sink.Actions);
    }

    // A pressed button must always be released, also when the practice starts in the middle of a drag
    [Fact]
    public void DuringThePractice_AReleaseStillGoesToWindows()
    {
        PracticeInputSink sink = new(_simulator.Input) { IsPracticing = true };

        sink.ReleaseLeftButton();
        sink.MoveCursor(10, 20);
        sink.RightClick();

        Assert.Equal(1, _simulator.Input.ReleaseCount);
        Assert.Equal((10, 20), (_simulator.Input.CursorX, _simulator.Input.CursorY));
        Assert.Equal(0, _simulator.Input.RightClickCount);
        Assert.Equal(["ReleaseLeftButton", "RightClick"], sink.Actions);
    }

    private void Swipe(HandPose pose, float start, float step)
    {
        for (int i = 1; i <= 8; i++)
        {
            Run(0.03, HandPoses.Create(pose, start + step * i));
        }
    }

    // Waits until the success of an exercise has been shown
    private void Finish()
    {
        Assert.IsType<DoneHint>(_coach.Hint);
        Run(1.7);
    }

    private void Run(double seconds, params NEXA.Domain.Tracking.Hand.TrackedHand[] hands)
    {
        for (double elapsed = 0; elapsed < seconds; elapsed += GestureSimulator.FrameTime.TotalSeconds)
        {
            _simulator.ShowFrame(hands);
            _coach.Update(new FrameContext(_frame, [.. hands], null));
        }
    }
}
