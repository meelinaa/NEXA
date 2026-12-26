using System;
using System.Collections.Generic;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.AwayLock;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="AwayLockDetector"/>, which locks the PC when nobody is there.
/// </summary>
public class AwayLockDetectorTests
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(100);

    private readonly FakeTimeProvider _time = new();
    private readonly AwayLockDetector _detector;
    private TimeSpan _idleTime = TimeSpan.FromHours(1);

    public AwayLockDetectorTests()
    {
        _detector = new AwayLockDetector(_time, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(10)) { Enabled = true };
    }

    [Fact]
    public void ItIsOffByDefault()
    {
        AwayLockDetector detector = new(_time, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(10));

        Assert.False(detector.Enabled);
        for (int i = 0; i < 1000; i++)
        {
            _time.Advance(FrameTime);
            Assert.False(detector.Update(false, true, _idleTime));
        }

        Assert.Equal(AwayState.Present, detector.State);
    }

    [Fact]
    public void WhenNobodyIsThere_ACountdownStarts_AndThePcIsLockedOnce()
    {
        Assert.Empty(Watch(TimeSpan.FromSeconds(59.8)));
        Assert.Equal(AwayState.Away, _detector.State);
        Assert.InRange(_detector.AwayFor.TotalSeconds, 59.6, 59.8);
        Assert.Equal(TimeSpan.FromSeconds(10), _detector.Remaining);

        Assert.Empty(Watch(TimeSpan.FromSeconds(3)));
        Assert.Equal(AwayState.Countdown, _detector.State);
        Assert.InRange(_detector.Remaining.TotalSeconds, 7.25, 7.35);

        List<TimeSpan> locks = Watch(TimeSpan.FromSeconds(60));

        Assert.Single(locks);
        Assert.InRange(locks[0].TotalSeconds, 7.25, 7.35); // 70 seconds after the start
        Assert.Equal(AwayState.Locked, _detector.State);
    }

    [Fact]
    public void AFaceOrAHand_EndsTheCountdown()
    {
        Watch(TimeSpan.FromSeconds(65));
        Assert.Equal(AwayState.Countdown, _detector.State);

        Watch(FrameTime, someoneVisible: true);

        Assert.Equal(AwayState.Present, _detector.State);
        Assert.Equal(TimeSpan.Zero, _detector.AwayFor);
        Assert.Empty(Watch(TimeSpan.FromSeconds(69.8)));
        Assert.Single(Watch(TimeSpan.FromSeconds(1)));
    }

    // Someone who types while looking elsewhere is still there
    [Fact]
    public void TheMouseAndTheKeyboard_CountAsPresence()
    {
        _idleTime = TimeSpan.FromSeconds(5);
        Assert.Empty(Watch(TimeSpan.FromSeconds(120)));
        Assert.Equal(TimeSpan.FromSeconds(5), _detector.AwayFor);

        // The time without input counts once it is shorter than the time without a face
        _idleTime = TimeSpan.FromSeconds(65);
        Watch(FrameTime);
        Assert.Equal(AwayState.Countdown, _detector.State);
        Assert.Equal(TimeSpan.FromSeconds(65), _detector.AwayFor);
    }

    // A covered or black camera does not show that nobody is there
    [Fact]
    public void AnImageWithoutContent_StartsTheTimeAgain()
    {
        Watch(TimeSpan.FromSeconds(65));

        Watch(FrameTime, imageHasContent: false);

        Assert.Equal(AwayState.Present, _detector.State);
        Assert.Empty(Watch(TimeSpan.FromSeconds(69.8)));
    }

    // If the camera fails, no images arrive. The time without images must not count as away.
    [Theory]
    [InlineData(0.9, true)]
    [InlineData(1.1, false)]
    public void AGapBetweenImages_StartsTheTimeAgain(double gapSeconds, bool locks)
    {
        Watch(TimeSpan.FromSeconds(65));

        _time.Advance(TimeSpan.FromSeconds(gapSeconds));
        _detector.Update(false, true, _idleTime);

        Assert.Equal(locks, Watch(TimeSpan.FromSeconds(5)).Count == 1);
    }

    [Fact]
    public void AfterLocking_NothingHappensUntilSomeoneIsVisible()
    {
        Assert.Single(Watch(TimeSpan.FromSeconds(71)));

        // Without images, without content and with input after unlocking, the PC is not locked again
        _time.Advance(TimeSpan.FromSeconds(30));
        Assert.Empty(Watch(TimeSpan.FromSeconds(1), imageHasContent: false));
        Assert.Empty(Watch(TimeSpan.FromSeconds(200)));
        Assert.Equal(AwayState.Locked, _detector.State);

        Watch(FrameTime, someoneVisible: true);
        Assert.Single(Watch(TimeSpan.FromSeconds(71)));
    }

    [Fact]
    public void Suspend_StartsTheTimeAgain_ButKeepsTheLock()
    {
        Watch(TimeSpan.FromSeconds(65));

        _detector.Suspend();
        Assert.Equal(AwayState.Present, _detector.State);
        Assert.Empty(Watch(TimeSpan.FromSeconds(69.8)));

        Watch(TimeSpan.FromSeconds(1));
        Assert.Equal(AwayState.Locked, _detector.State);
        _detector.Suspend();
        Assert.Equal(AwayState.Locked, _detector.State);
    }

    // During a long emergency stop, the time without images must not count either
    [Fact]
    public void AfterSuspend_TheTimeBeforeIsForgotten()
    {
        Watch(TimeSpan.FromSeconds(30));
        _detector.Suspend();
        _time.Advance(TimeSpan.FromMinutes(5));

        Assert.Empty(Watch(TimeSpan.FromSeconds(69.8)));
    }

    [Fact]
    public void SwitchingOff_EndsTheCountdown()
    {
        Watch(TimeSpan.FromSeconds(65));

        _detector.Enabled = false;
        Watch(FrameTime);

        Assert.Equal(AwayState.Present, _detector.State);
        _detector.Enabled = true;
        Assert.Empty(Watch(TimeSpan.FromSeconds(69.8)));
    }

    private List<TimeSpan> Watch(TimeSpan duration, bool someoneVisible = false, bool imageHasContent = true)
    {
        List<TimeSpan> locks = [];
        for (TimeSpan elapsed = TimeSpan.Zero; elapsed < duration; elapsed += FrameTime)
        {
            _time.Advance(FrameTime);
            if (_detector.Update(someoneVisible, imageHasContent, _idleTime))
            {
                locks.Add(elapsed + FrameTime);
            }
        }

        return locks;
    }
}
