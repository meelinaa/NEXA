using System;
using System.Linq;
using NEXA.Application.Gestures;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.Arbitration;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Application.Gestures;

/// <summary>
/// Unit tests for <see cref="GestureCoordinator"/>.
/// </summary>
public sealed class GestureCoordinatorTests : IDisposable
{
    private readonly Mat _frame = new(720, 1280, MatType.CV_8UC3);
    private readonly GestureArbitrator _arbitrator = new();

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
    public void AnError_DoesNotAffectOtherGestures()
    {
        StubGesture broken = new("Broken") { ProcessError = new InvalidOperationException(), IsEngaged = true };
        StubGesture working = new("Working");
        GestureCoordinator coordinator = Create(broken, working);

        RunFrame(coordinator);

        Assert.Equal((1, 1), (working.ProcessCount, working.RenderCount));
        Assert.Equal(1, broken.SuspendCount);
        Assert.Null(_arbitrator.ActiveGesture);
        Assert.True(broken.Enabled);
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

    private GestureCoordinator Create(params StubGesture[] gestures)
    {
        return new GestureCoordinator(gestures.Cast<IGestureController>(), _arbitrator);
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

        public Exception? ProcessError { get; set; }

        public Exception? RenderError { get; set; }

        public Exception? SuspendError { get; set; }

        public int ProcessCount { get; private set; }

        public int RenderCount { get; private set; }

        public int SuspendCount { get; private set; }

        public void Process(FrameContext context)
        {
            ProcessCount++;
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
