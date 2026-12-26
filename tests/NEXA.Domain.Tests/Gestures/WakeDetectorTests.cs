using System;
using System.Collections.Generic;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.Wake;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="WakeDetector"/>, which decides whether the gestures work.
/// </summary>
public class WakeDetectorTests
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(20);

    private readonly FakeTimeProvider _time = new();
    private readonly WakeDetector _detector;

    public WakeDetectorTests()
    {
        _detector = new WakeDetector(_time, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30));
    }

    [Fact]
    public void NexaStarts_Asleep()
    {
        Assert.False(_detector.IsAwake);
        Assert.Null(_detector.HoldPosition);
        Assert.Equal(0f, _detector.Progress);
    }

    [Fact]
    public void AnOpenHandHeldStillForOneSecond_WakesNexaOnce()
    {
        List<WakeChange> changes = Hold(HandPoses.Create(HandPose.Open), TimeSpan.FromSeconds(0.98));
        Assert.DoesNotContain(WakeChange.WokeUp, changes);
        Assert.False(_detector.IsAwake);
        Assert.InRange(_detector.Progress, 0.95f, 0.99f);

        changes = Hold(HandPoses.Create(HandPose.Open), TimeSpan.FromSeconds(0.5));

        Assert.Equal([WakeChange.WokeUp], changes.FindAll(change => change != WakeChange.None));
        Assert.True(_detector.IsAwake);
        Assert.Null(_detector.HoldPosition);
    }

    [Theory]
    [InlineData(0.2, true)]
    [InlineData(0.3, false)]
    public void TheHand_MayOnlyMoveALittle(double palmSizes, bool wakes)
    {
        TrackedHand hand = HandPoses.Create(HandPose.Open, 640, 360, 100);
        float distance = (float)(palmSizes * hand.PalmSize);

        for (int i = 0; i < 60; i++)
        {
            Update(HandPoses.Create(HandPose.Open, 640 + (i % 2 == 0 ? 0 : distance), 360, 100));
        }

        Assert.Equal(wakes, _detector.IsAwake);
    }

    [Theory]
    [InlineData(HandPose.Pointing)]
    [InlineData(HandPose.Fist)]
    [InlineData(HandPose.Peace)]
    public void OtherPoses_DoNotWakeNexa(HandPose pose)
    {
        Hold(HandPoses.Create(pose), TimeSpan.FromSeconds(3));

        Assert.False(_detector.IsAwake);
        Assert.Null(_detector.HoldPosition);
    }

    // Otherwise, two hands that are held one after another for half a second would also count
    [Fact]
    public void AnotherHand_StartsTheHoldAgain()
    {
        Hold(Create(1), TimeSpan.FromSeconds(0.6));
        Hold(Create(2), TimeSpan.FromSeconds(0.6));
        Assert.False(_detector.IsAwake);

        Hold(Create(2), TimeSpan.FromSeconds(0.5));
        Assert.True(_detector.IsAwake);
    }

    [Fact]
    public void ThePrimaryHand_Counts()
    {
        TrackedHand other = Create(1, x: 300);
        other.IsPrimary = false;
        TrackedHand primary = Create(2, x: 900);

        Update(other, primary);

        Assert.Equal(primary.PalmCenter, _detector.HoldPosition);
    }

    [Fact]
    public void WithoutHands_NexaFallsAsleepAfterThirtySeconds()
    {
        Wake();

        List<WakeChange> changes = Hold(null, TimeSpan.FromSeconds(29.9));
        Assert.True(_detector.IsAwake);
        changes.AddRange(Hold(null, TimeSpan.FromSeconds(1)));

        Assert.Equal([WakeChange.FellAsleep], changes.FindAll(change => change != WakeChange.None));
        Assert.False(_detector.IsAwake);
    }

    [Fact]
    public void AVisibleHand_KeepsNexaAwake()
    {
        Wake();

        for (int i = 0; i < 4; i++)
        {
            Hold(null, TimeSpan.FromSeconds(20));
            Hold(HandPoses.Create(HandPose.Fist), TimeSpan.FromSeconds(0.1));
        }

        Assert.True(_detector.IsAwake);
    }

    [Fact]
    public void Sleep_EndsAtOnce()
    {
        Wake();

        _detector.Sleep();

        Assert.False(_detector.IsAwake);
        Assert.Equal(WakeChange.None, Update());
    }

    private static TrackedHand Create(int id, float x = 640)
    {
        TrackedHand hand = HandPoses.Create(HandPose.Open, x);
        hand.Id = id;
        return hand;
    }

    private void Wake()
    {
        Hold(HandPoses.Create(HandPose.Open), TimeSpan.FromSeconds(1.1));
        Assert.True(_detector.IsAwake);
    }

    private List<WakeChange> Hold(TrackedHand? hand, TimeSpan duration)
    {
        List<WakeChange> changes = [];
        for (TimeSpan elapsed = TimeSpan.Zero; elapsed < duration; elapsed += FrameTime)
        {
            changes.Add(hand == null ? Update() : Update(hand));
        }

        return changes;
    }

    private WakeChange Update(params TrackedHand[] hands)
    {
        _time.Advance(FrameTime);
        return _detector.Update(hands);
    }
}
