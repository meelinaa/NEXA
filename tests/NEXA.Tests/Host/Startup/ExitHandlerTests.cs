using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NEXA.Startup;
using Xunit;

namespace NEXA.Tests.Host.Startup;

/// <summary>
/// Unit tests for <see cref="ExitHandler"/>. The tests call its methods like Windows does.
/// </summary>
public sealed class ExitHandlerTests
{
    private static readonly TimeSpan LongEnough = TimeSpan.FromSeconds(10);

    [Fact]
    public void FirstCtrlC_EndsTheMainLoop_AndTheSecondOneEndsNexaImmediately()
    {
        using ExitHandler exit = new();
        Assert.False(exit.Token.IsCancellationRequested);

        Assert.True(Press(exit));
        Assert.True(exit.Token.IsCancellationRequested);
        Assert.False(Press(exit));

        static bool Press(ExitHandler exit)
        {
            PosixSignalContext context = new(PosixSignal.SIGINT);
            exit.HandleInterrupt(context);
            return context.Cancel;
        }
    }

    // Windows ends the program as soon as the method returns.
    [Fact]
    public async Task ClosingTheConsole_WaitsForTheCleanup()
    {
        ExitHandler exit = new(Timeout.InfiniteTimeSpan);
        Task closing = Task.Run(() => exit.HandleClose(new PosixSignalContext(PosixSignal.SIGHUP)), TestContext.Current.CancellationToken);

        Assert.True(exit.Token.WaitHandle.WaitOne(LongEnough));
        await Assert.ThrowsAsync<TimeoutException>(() =>
            closing.WaitAsync(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken));

        exit.Dispose();
        await closing.WaitAsync(LongEnough, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ClosingTheConsole_DoesNotWaitForever()
    {
        using ExitHandler exit = new(TimeSpan.FromMilliseconds(50));

        Task closing = Task.Run(() => exit.HandleClose(new PosixSignalContext(PosixSignal.SIGHUP)), TestContext.Current.CancellationToken);
        await closing.WaitAsync(LongEnough, TestContext.Current.CancellationToken);

        Assert.True(exit.Token.IsCancellationRequested);
    }
}
