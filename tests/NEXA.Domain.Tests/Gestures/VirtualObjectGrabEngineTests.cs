using System;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.VirtualObject;
using NEXA.Domain.Tracking.Hand;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="VirtualObjectGrabEngine"/>.
/// </summary>
public class VirtualObjectGrabEngineTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly VirtualObjectGrabEngine _engine;
    private readonly TestObject _target = new() { X = 600, Y = 400 };

    public VirtualObjectGrabEngineTests()
    {
        _engine = new VirtualObjectGrabEngine(_time);
    }

    // The object must not jump to the hand. It keeps its distance to the hand instead.
    [Fact]
    public void AFistHeldForTwoSeconds_MovesTheObject()
    {
        Update(650, 420, HandGesture.Fist);
        _time.Advance(TimeSpan.FromSeconds(1.99));
        Update(650, 420, HandGesture.Fist);
        Assert.False(_engine.State.Active);

        _time.Advance(TimeSpan.FromSeconds(0.01));
        Update(650, 420, HandGesture.Fist);
        Assert.True(_engine.State.Active);
        Assert.Equal((600, 400), (_target.X, _target.Y));

        Update(700, 380, HandGesture.Fist);
        Assert.Equal((650, 360), (_target.X, _target.Y));
    }

    [Theory]
    [InlineData(-5000, -5000, 50, 50)]
    [InlineData(5000, 5000, 1230, 670)]
    public void TheObject_StaysInsideTheImage(float x, float y, double expectedX, double expectedY)
    {
        Grab();

        Update(x, y, HandGesture.Fist);

        Assert.Equal((expectedX, expectedY), (_target.X, _target.Y));
    }

    [Fact]
    public void AnOpenHand_ReleasesTheObject()
    {
        Grab();

        Update(700, 420, HandGesture.OpenPalm);
        Update(800, 420, HandGesture.Fist); // The fist has to be held again

        Assert.False(_engine.State.Active);
        Assert.Equal((600, 400), (_target.X, _target.Y));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMissingHandOrAReset_ReleasesTheObject(bool reset)
    {
        Grab();

        if (reset)
        {
            _engine.Reset();
        }
        else
        {
            _engine.HandleNoHand();
        }

        Assert.False(_engine.State.Active);
        Assert.False(_engine.State.FistTimer.IsRunning);
        Assert.Equal(0, _engine.State.HoldDurationSeconds);
    }

    private void Grab()
    {
        Update(650, 420, HandGesture.Fist);
        _time.Advance(TimeSpan.FromSeconds(2));
        Update(650, 420, HandGesture.Fist);
        Assert.True(_engine.State.Active);
    }

    private void Update(float x, float y, HandGesture gesture)
    {
        _engine.UpdateGrab(_target, new Vector2(x, y), gesture, 1280, 720);
    }
}
