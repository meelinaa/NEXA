using System;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures;
using NEXA.Domain.Gestures.Mouse;
using NEXA.Domain.Tracking.Hand;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Domain.Tests.Gestures;

/// <summary>
/// Unit tests for <see cref="DwellClickDetector"/> and <see cref="PointerActivation"/>.
/// </summary>
public class DwellClickDetectorTests
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(33);

    private readonly FakeTimeProvider _time = new();
    private readonly DwellClickDetector _detector;

    public DwellClickDetectorTests()
    {
        _detector = new DwellClickDetector(new ScreenCoordinateMapper(TestScreens.CreateSingle(1920, 1080)), _time);
    }

    [Fact]
    public void RestingHand_ClicksAfterTheDwellTime()
    {
        Assert.Equal(0, CountClicks(TimeSpan.FromSeconds(0.8), CreateHand(HandGesture.Pointing)));
        Assert.Equal(1, CountClicks(TimeSpan.FromSeconds(0.3), CreateHand(HandGesture.Pointing)));
    }

    [Fact]
    public void RestingHand_ClicksOnlyOnce()
    {
        Assert.Equal(1, CountClicks(TimeSpan.FromSeconds(6), CreateHand(HandGesture.Pointing)));
    }

    [Fact]
    public void AfterMovingAway_TheHandCanClickAgain()
    {
        Assert.Equal(1, CountClicks(TimeSpan.FromSeconds(2), CreateHand(HandGesture.Pointing, x: 500)));
        Assert.Equal(1, CountClicks(TimeSpan.FromSeconds(2), CreateHand(HandGesture.Pointing, x: 700)));
    }

    [Fact]
    public void AfterPointingAgain_TheSamePositionCanBeClickedAgain()
    {
        Assert.Equal(1, CountClicks(TimeSpan.FromSeconds(2), CreateHand(HandGesture.Pointing)));
        Assert.Equal(0, CountClicks(TimeSpan.FromSeconds(1), CreateHand(HandGesture.OpenPalm)));
        Assert.Equal(1, CountClicks(TimeSpan.FromSeconds(2), CreateHand(HandGesture.Pointing)));
    }

    // Another gesture can take over for a moment. This must not cause a second click at the same position.
    [Fact]
    public void AfterSuspend_ARestingHandDoesNotClickAgain()
    {
        Assert.Equal(1, CountClicks(TimeSpan.FromSeconds(2), CreateHand(HandGesture.Pointing)));

        _detector.Suspend();

        Assert.False(_detector.IsPointing);
        Assert.Equal(0, CountClicks(TimeSpan.FromSeconds(2), CreateHand(HandGesture.Pointing)));
    }

    [Theory]
    [InlineData(HandGesture.Pointing, true)]
    [InlineData(HandGesture.Pinch, true)]
    [InlineData(HandGesture.PinchClosed, true)]
    [InlineData(HandGesture.Peace, false)]
    [InlineData(HandGesture.HandUp, false)]
    [InlineData(HandGesture.OpenPalm, false)]
    [InlineData(HandGesture.L, false)]
    [InlineData(HandGesture.Fist, false)]
    public void OnlyPointingAndPinching_ControlThePointer(HandGesture gesture, bool expected)
    {
        TrackedHand hand = CreateHand(gesture);

        _detector.Update(hand, 1280, 720);
        (int? x, int? y, _) = _detector.Update(hand, 1280, 720);

        Assert.Equal(expected, _detector.IsPointing);
        Assert.Equal(expected, x.HasValue && y.HasValue);
    }

    [Fact]
    public void ASinglePointingFrame_DoesNotStartThePointer()
    {
        _detector.Update(CreateHand(HandGesture.Peace), 1280, 720);
        (int? x, _, _) = _detector.Update(CreateHand(HandGesture.Pointing), 1280, 720);

        Assert.Null(x);
        Assert.False(_detector.IsPointing);
    }

    [Fact]
    public void AShortInterruption_KeepsThePointerAndTheClickProgress()
    {
        CountClicks(TimeSpan.FromSeconds(0.5), CreateHand(HandGesture.Pointing));
        double progress = _detector.DwellState.HoverProgress;

        _time.Advance(FrameTime);
        (int? x, _, bool clicked) = _detector.Update(null, 1280, 720);

        Assert.Null(x);
        Assert.False(clicked);
        Assert.True(_detector.IsPointing);
        Assert.Equal(progress, _detector.DwellState.HoverProgress);
        Assert.Equal(1, CountClicks(TimeSpan.FromSeconds(0.5), CreateHand(HandGesture.Pointing)));
    }

    [Fact]
    public void ALongInterruption_StopsThePointer()
    {
        CountClicks(TimeSpan.FromSeconds(0.5), CreateHand(HandGesture.Pointing));

        _time.Advance(TimeSpan.FromMilliseconds(150));
        _detector.Update(null, 1280, 720);

        Assert.False(_detector.IsPointing);
        Assert.Equal(0.0, _detector.DwellState.HoverProgress);
    }

    [Fact]
    public void WhenDisabled_ThePointerStops()
    {
        CountClicks(TimeSpan.FromSeconds(0.5), CreateHand(HandGesture.Pointing));

        _detector.Enabled = false;
        (int? x, _, _) = _detector.Update(CreateHand(HandGesture.Pointing), 1280, 720);

        Assert.Null(x);
        Assert.False(_detector.IsPointing);
    }

    private int CountClicks(TimeSpan duration, TrackedHand hand)
    {
        int clicks = 0;
        for (TimeSpan elapsed = TimeSpan.Zero; elapsed < duration; elapsed += FrameTime)
        {
            _time.Advance(FrameTime);
            if (_detector.Update(hand, 1280, 720).shouldClick)
            {
                clicks++;
            }
        }

        return clicks;
    }

    private static TrackedHand CreateHand(HandGesture gesture, float x = 640)
    {
        TrackedHand hand = new() { Gesture = gesture };
        hand.SmoothedLandmarks2D[8] = new Vector2(x, 360);
        return hand;
    }
}
