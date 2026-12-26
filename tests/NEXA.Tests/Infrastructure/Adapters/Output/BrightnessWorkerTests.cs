using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using NEXA.Infrastructure.Adapters.Output.Brightness;
using Xunit;

namespace NEXA.Tests.Infrastructure.Adapters.Output;

/// <summary>
/// Tests that slow screens never hold up NEXA. The real brightness of the screens is never changed.
/// </summary>
public sealed class BrightnessWorkerTests : IDisposable
{
    private readonly SlowBackend _backend = new();
    private readonly BrightnessWorker _worker;

    public BrightnessWorkerTests()
    {
        _worker = new BrightnessWorker(_backend);
    }

    public void Dispose()
    {
        _backend.Release.Set();
        _worker.Dispose();
    }

    // The main loop must never wait for a screen
    [Fact]
    public void ASlowScreen_DoesNotHoldUpTheCaller()
    {
        Stopwatch watch = Stopwatch.StartNew();

        for (int percent = 0; percent <= 100; percent++)
        {
            _worker.SetBrightness(percent);
        }

        Assert.True(watch.ElapsedMilliseconds < 500, $"{watch.ElapsedMilliseconds} ms");
        Assert.Equal(100, _worker.Brightness);
    }

    // While the screen is busy, only the newest value is kept
    [Fact]
    public void WhileTheScreenIsBusy_OnlyTheNewestValueIsSent()
    {
        _worker.SetBrightness(10);
        Assert.True(_backend.Started.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));

        for (int percent = 11; percent <= 60; percent++)
        {
            _worker.SetBrightness(percent);
        }

        _backend.Release.Set();
        Assert.True(SpinWait.SpinUntil(() => _worker.SentCount == 2, TimeSpan.FromSeconds(5)));
        Thread.Sleep(100);

        Assert.Equal([10, 60], _backend.Written);

        // Reading the brightness later does not send the last value again
        _ = _worker.Brightness;
        Thread.Sleep(200);
        Assert.Equal(2, _worker.SentCount);
    }

    [Theory]
    [InlineData(-20, 0)]
    [InlineData(150, 100)]
    public void TheBrightness_StaysBetween0And100(int percent, int expected)
    {
        _backend.Release.Set();

        _worker.SetBrightness(percent);

        Assert.True(SpinWait.SpinUntil(() => _worker.SentCount == 1, TimeSpan.FromSeconds(5)));
        Assert.Equal([expected], _backend.Written);
    }

    // The brightness is only read when it is needed, and in the background
    [Fact]
    public void TheBrightness_IsReadInTheBackground()
    {
        _backend.Release.Set();
        _backend.Current = 70;

        Assert.Null(_worker.Brightness);
        Assert.True(SpinWait.SpinUntil(() => _worker.Brightness == 70, TimeSpan.FromSeconds(5)));

        // The screens are read only once
        _worker.SetBrightness(20);
        _worker.SetBrightness(30);
        Assert.True(SpinWait.SpinUntil(() => _worker.SentCount >= 1, TimeSpan.FromSeconds(5)));
        Thread.Sleep(100);
        Assert.Equal(1, _backend.ReadCount);
    }

    // A screen that fails must not end NEXA
    [Fact]
    public void AnError_IsOnlyLogged()
    {
        _backend.Release.Set();
        _backend.Fail = true;

        _worker.SetBrightness(30);
        Assert.True(SpinWait.SpinUntil(() => _backend.Attempts == 1, TimeSpan.FromSeconds(5)));

        _backend.Fail = false;
        _worker.SetBrightness(40);
        Assert.True(SpinWait.SpinUntil(() => _worker.SentCount == 1, TimeSpan.FromSeconds(5)));
        Assert.Equal([40], _backend.Written);
    }

    [Theory]
    [InlineData(50, 100u, 50u)]
    [InlineData(33, 255u, 84u)]
    [InlineData(120, 100u, 100u)]
    [InlineData(-5, 100u, 0u)]
    public void Percent_IsConvertedToTheScaleOfTheMonitor(int percent, uint maximum, uint expected)
    {
        Assert.Equal(expected, WindowsBrightnessBackend.ToMonitorValue(percent, maximum));
    }

    [Theory]
    [InlineData(84u, 255u, 33)]
    [InlineData(300u, 255u, 100)]
    [InlineData(5u, 0u, null)]
    public void TheValueOfTheMonitor_IsConvertedToPercent(uint value, uint maximum, int? expected)
    {
        Assert.Equal(expected, WindowsBrightnessBackend.ToPercent(value, maximum));
    }

    // Reading changes nothing on the screens, so the test can use the real functions
    [Fact]
    public void TheRealScreens_CanBeRead()
    {
        int? brightness = new WindowsBrightnessBackend().Read();

        Assert.True(brightness is null or (>= 0 and <= 100), $"{brightness}");
    }

    private sealed class SlowBackend : IBrightnessBackend
    {
        private int _attempts;
        private int _reads;

        public ManualResetEventSlim Started { get; } = new();

        public ManualResetEventSlim Release { get; } = new();

        public ConcurrentQueue<int> Written { get; } = new();

        public volatile bool Fail;

        public int? Current { get; set; }

        public int Attempts => Volatile.Read(ref _attempts);

        public int ReadCount => Volatile.Read(ref _reads);

        public int? Read()
        {
            Interlocked.Increment(ref _reads);
            return Current;
        }

        // An attempt only counts when it is over, so that a test can change Fail afterwards without a race
        public void Write(int percent)
        {
            bool fail = Fail;
            Started.Set();
            Release.Wait(TimeSpan.FromSeconds(10));
            try
            {
                if (fail)
                {
                    throw new InvalidOperationException("The monitor does not answer");
                }

                Written.Enqueue(percent);
            }
            finally
            {
                Interlocked.Increment(ref _attempts);
            }
        }
    }
}
