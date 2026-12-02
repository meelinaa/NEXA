using System;
using System.Linq;
using Microsoft.Extensions.Time.Testing;
using NEXA.Application.Abstractions;
using NEXA.Application.Gestures;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.Arbitration;
using NEXA.Domain.Gestures.Wake;
using NEXA.Domain.Tracking.Hand;
using NEXA.Tests.Fakes;
using NEXA.TestSupport;
using OpenCvSharp;
using Serilog.Events;
using Xunit;

namespace NEXA.Tests.Application.Gestures;

/// <summary>
/// Unit tests for <see cref="GestureCoordinator"/>.
/// </summary>
public sealed class GestureCoordinatorTests : IDisposable
{
    private readonly Mat _frame = new(720, 1280, MatType.CV_8UC3);
    private readonly GestureArbitrator _arbitrator = new();
    private readonly EmergencyStop _emergencyStop = new();
    private readonly FakeTimeProvider _time = new();

    public void Dispose()
    {
        _frame.Dispose();
    }

    [Fact]
    public void AGestureInProgress_BlocksOthersAndTellsThemToStop()
    {
        StubGesture first = new("First");
        StubGesture second = new("Second");
        GestureCoordinator coordinator = Create(first, second);

        RunFrame(coordinator);
        Assert.Equal((1, 0), (second.ProcessCount, second.SuspendCount));

        first.IsEngaged = true;
        RunFrame(coordinator);

        Assert.Equal("First", _arbitrator.ActiveGesture);
        Assert.Equal((1, 1), (second.ProcessCount, second.SuspendCount));
    }

    [Fact]
    public void WhenAGestureIsFinished_OthersCanRunInTheSameFrame()
    {
        StubGesture first = new("First") { IsEngaged = true };
        StubGesture second = new("Second");
        GestureCoordinator coordinator = Create(first, second);
        RunFrame(coordinator);

        first.IsEngaged = false;
        RunFrame(coordinator);

        Assert.Null(_arbitrator.ActiveGesture);
        Assert.Equal(1, second.ProcessCount);
    }

    [Fact]
    public void AHigherPriority_InterruptsTheActiveGesture()
    {
        StubGesture twoHands = new("TwoHands") { Priority = GesturePriority.TwoHands };
        StubGesture pointer = new("Pointer") { Priority = GesturePriority.Pointer, IsEngaged = true };
        GestureCoordinator coordinator = Create(twoHands, pointer);
        RunFrame(coordinator);
        Assert.Equal("Pointer", _arbitrator.ActiveGesture);

        twoHands.IsEngaged = true;
        RunFrame(coordinator);

        Assert.Equal("TwoHands", _arbitrator.ActiveGesture);
        Assert.Equal(1, pointer.SuspendCount);
    }

    [Fact]
    public void ALowerPriority_CannotInterruptTheActiveGesture()
    {
        StubGesture scroll = new("Scroll");
        StubGesture pointer = new("Pointer") { Priority = GesturePriority.Pointer, IsEngaged = true };
        GestureCoordinator coordinator = Create(scroll, pointer);
        RunFrame(coordinator);

        scroll.IsEngaged = true;
        RunFrame(coordinator);

        Assert.Equal("Pointer", _arbitrator.ActiveGesture);
        Assert.Equal(1, scroll.SuspendCount);
    }

    [Fact]
    public void ADisabledGesture_IsStoppedAndDoesNotBlockOthers()
    {
        StubGesture first = new("First") { IsEngaged = true };
        StubGesture second = new("Second");
        GestureCoordinator coordinator = Create(first, second);
        RunFrame(coordinator);

        first.Enabled = false;
        RunFrame(coordinator);

        Assert.Null(_arbitrator.ActiveGesture);
        Assert.Equal((1, 1), (first.ProcessCount, first.SuspendCount));
        Assert.Equal(1, second.ProcessCount);
    }

    [Fact]
    public void AnError_IsLoggedAndDoesNotAffectOtherGestures()
    {
        using LogEntries log = LogEntries.Collect();
        StubGesture broken = new("Broken") { ProcessError = new InvalidOperationException(), IsEngaged = true };
        StubGesture working = new("Working");
        GestureCoordinator coordinator = Create(broken, working);

        RunFrame(coordinator);

        Assert.Equal((1, 1), (working.ProcessCount, working.RenderCount));
        Assert.Equal(1, broken.SuspendCount);
        Assert.Null(_arbitrator.ActiveGesture);
        Assert.True(broken.Enabled);

        LogEvent entry = Assert.Single(log.All);
        Assert.Equal(LogEventLevel.Error, entry.Level);
        Assert.Same(broken.ProcessError, entry.Exception);
        Assert.Contains("Broken", Assert.Single(log.Messages));
    }

    [Fact]
    public void RepeatedErrors_SwitchOnlyThisGestureOff()
    {
        StubGesture broken = new("Broken") { ProcessError = new InvalidOperationException() };
        StubGesture working = new("Working");
        GestureCoordinator coordinator = Create(broken, working);

        for (int i = 0; i < 10; i++)
        {
            RunFrame(coordinator);
        }

        Assert.False(broken.Enabled);
        Assert.Equal(GestureCoordinator.MaxFailedFrames, broken.ProcessCount);
        Assert.True(working.Enabled);
        Assert.Equal(10, working.ProcessCount);
    }

    [Fact]
    public void OccasionalErrors_DoNotSwitchTheGestureOff()
    {
        StubGesture unstable = new("Unstable");
        GestureCoordinator coordinator = Create(unstable);

        for (int i = 0; i < 12; i++)
        {
            unstable.ProcessError = i % 3 == 2 ? null : new InvalidOperationException();
            RunFrame(coordinator);
        }

        Assert.True(unstable.Enabled);
        Assert.Equal(12, unstable.ProcessCount);
    }

    // Updating and drawing both fail, but this is still only one failed frame.
    [Fact]
    public void SeveralErrorsInOneFrame_CountOnce()
    {
        StubGesture broken = new("Broken")
        {
            ProcessError = new InvalidOperationException(),
            RenderError = new InvalidOperationException()
        };
        GestureCoordinator coordinator = Create(broken);

        for (int i = 0; i < GestureCoordinator.MaxFailedFrames - 1; i++)
        {
            RunFrame(coordinator);
        }

        Assert.True(broken.Enabled);
        RunFrame(coordinator);
        Assert.False(broken.Enabled);
    }

    [Fact]
    public void DrawingErrors_AlsoSwitchTheGestureOff()
    {
        StubGesture broken = new("Broken") { RenderError = new InvalidOperationException() };
        GestureCoordinator coordinator = Create(broken);

        for (int i = 0; i < GestureCoordinator.MaxFailedFrames; i++)
        {
            RunFrame(coordinator);
        }

        Assert.False(broken.Enabled);
    }

    [Fact]
    public void AGestureThatCannotBeStopped_DoesNotBlockOthers()
    {
        StubGesture broken = new("Broken") { IsEngaged = true };
        StubGesture working = new("Working");
        GestureCoordinator coordinator = Create(broken, working);
        RunFrame(coordinator);

        broken.ProcessError = new InvalidOperationException();
        broken.SuspendError = new InvalidOperationException();
        RunFrame(coordinator);

        Assert.Null(_arbitrator.ActiveGesture);
        Assert.Equal(1, working.ProcessCount);
    }

    [Fact]
    public void AfterAGapInTheVideo_AllGesturesStartOver()
    {
        StubGesture active = new("Active") { IsEngaged = true };
        StubGesture other = new("Other");
        GestureCoordinator coordinator = Create(active, other);
        RunFrame(coordinator);

        _time.Advance(GestureCoordinator.MaxFrameGap + TimeSpan.FromMilliseconds(1));
        active.IsEngaged = false;
        RunFrame(coordinator);

        Assert.Equal((2, 1), (active.ProcessCount, active.SuspendCount));
        Assert.Equal((1, 2), (other.ProcessCount, other.SuspendCount)); // Also suspended once by the active gesture
        Assert.Null(_arbitrator.ActiveGesture);
    }

    [Fact]
    public void SlowFrames_DoNotInterruptTheGestures()
    {
        StubGesture gesture = new("Gesture") { IsEngaged = true };
        GestureCoordinator coordinator = Create(gesture);

        for (int i = 0; i < 3; i++)
        {
            _time.Advance(GestureCoordinator.MaxFrameGap);
            RunFrame(coordinator);
        }

        Assert.Equal((3, 0), (gesture.ProcessCount, gesture.SuspendCount));
    }

    [Fact]
    public void EmergencyStop_StopsAllGesturesUntilItIsReset()
    {
        StubGesture active = new("Active") { IsEngaged = true };
        StubGesture other = new("Other");
        GestureCoordinator coordinator = Create(active, other);
        RunFrame(coordinator);
        Assert.Equal("Active", _arbitrator.ActiveGesture);

        _emergencyStop.Activate();
        RunFrame(coordinator);
        RunFrame(coordinator);

        Assert.Null(_arbitrator.ActiveGesture);
        Assert.Equal((1, 2), (active.ProcessCount, active.SuspendCount));
        Assert.Equal((0, 3), (other.ProcessCount, other.SuspendCount)); // Also suspended once by the active gesture
        Assert.True(active.Enabled && other.Enabled);

        _emergencyStop.Reset();
        RunFrame(coordinator);

        Assert.Equal(2, active.ProcessCount);
    }

    // The stop comes from another thread, so it can happen at any time.
    [Fact]
    public void EmergencyStop_AlsoWorksWithinAFrame()
    {
        StubGesture first = new("First") { OnProcess = _emergencyStop.Activate };
        StubGesture second = new("Second");
        GestureCoordinator coordinator = Create(first, second);

        RunFrame(coordinator);

        Assert.Equal(1, first.ProcessCount);
        Assert.Equal((0, 1), (second.ProcessCount, second.SuspendCount));
    }

    // While NEXA sleeps, no gesture runs. The frame in which it wakes up only starts them all over.
    [Fact]
    public void WhileNexaSleeps_NoGestureRuns_AndWakingUpStartsThemOver()
    {
        StubGesture gesture = new("mouse") { IsEngaged = true };
        WakeDetector wake = new(_time, TimeSpan.FromSeconds(0.1), TimeSpan.FromSeconds(30));
        GestureCoordinator coordinator = new([gesture], _arbitrator, _emergencyStop, _time, wake);
        TrackedHand hand = HandPoses.Create(HandPose.Open);

        RunFrame(coordinator, hand);
        RunFrame(coordinator, hand);
        Assert.Equal(0, gesture.ProcessCount);
        Assert.False(wake.IsAwake);

        RunFrame(coordinator, hand);
        Assert.True(wake.IsAwake);
        Assert.Equal(0, gesture.ProcessCount);
        int suspended = gesture.SuspendCount;

        RunFrame(coordinator, hand);
        Assert.Equal(1, gesture.ProcessCount);
        Assert.Equal(suspended, gesture.SuspendCount);
        Assert.Equal("mouse", _arbitrator.ActiveGesture);

        wake.Sleep();
        RunFrame(coordinator);
        Assert.Equal(1, gesture.ProcessCount);
        Assert.Null(_arbitrator.ActiveGesture);
    }

    // Locking the PC when nobody is there must also work while NEXA sleeps, because then nobody is there
    [Fact]
    public void WhileNexaSleeps_OnlyFunctionsWithoutHandsRun()
    {
        StubGesture hands = new("mouse");
        StubGesture watcher = new("away") { WorksWhileAsleep = true };
        WakeDetector wake = new(_time, TimeSpan.FromSeconds(0.1), TimeSpan.FromSeconds(30));
        GestureCoordinator coordinator = new([hands, watcher], _arbitrator, _emergencyStop, _time, wake);

        RunFrame(coordinator, HandPoses.Create(HandPose.Fist));
        RunFrame(coordinator, HandPoses.Create(HandPose.Fist));

        Assert.Equal(0, hands.ProcessCount);
        Assert.Equal(2, hands.SuspendCount);
        Assert.Equal(2, watcher.ProcessCount);
        Assert.Equal(0, watcher.SuspendCount);
    }

    private GestureCoordinator Create(params StubGesture[] gestures)
    {
        return new GestureCoordinator(gestures.Cast<IGestureController>(), _arbitrator, _emergencyStop, _time);
    }

    private void RunFrame(GestureCoordinator coordinator, TrackedHand hand)
    {
        _time.Advance(TimeSpan.FromMilliseconds(60));
        FrameContext context = new(_frame, [hand], null);
        coordinator.Process(context);
        coordinator.Render(context);
    }

    private void RunFrame(GestureCoordinator coordinator)
    {
        FrameContext context = new(_frame, [], null);
        coordinator.Process(context);
        coordinator.Render(context);
    }

    private sealed class StubGesture(string name) : IGestureController
    {
        public string Name { get; } = name;

        public bool Enabled { get; set; } = true;

        public GesturePriority Priority { get; set; } = GesturePriority.OneHand;

        public bool IsEngaged { get; set; }

        public bool WorksWhileAsleep { get; set; }

        public Action? OnProcess { get; set; }

        public Exception? ProcessError { get; set; }

        public Exception? RenderError { get; set; }

        public Exception? SuspendError { get; set; }

        public int ProcessCount { get; private set; }

        public int RenderCount { get; private set; }

        public int SuspendCount { get; private set; }

        public void Process(FrameContext context)
        {
            ProcessCount++;
            OnProcess?.Invoke();
            ThrowIfSet(ProcessError);
        }

        public void Render(FrameContext context)
        {
            RenderCount++;
            ThrowIfSet(RenderError);
        }

        public void Suspend()
        {
            SuspendCount++;
            ThrowIfSet(SuspendError);
        }

        private static void ThrowIfSet(Exception? error)
        {
            if (error != null)
            {
                throw error;
            }
        }
    }
}
