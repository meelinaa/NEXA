using System;
using System.Numerics;
using Microsoft.Extensions.Time.Testing;
using NEXA.Application.Abstractions;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.AwayLock;
using NEXA.Domain.Tracking.Face;
using NEXA.Domain.Tracking.Hand;
using NEXA.Presentation.Gestures.AwayLock;
using NEXA.Tests.Fakes;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Presentation.Gestures;

/// <summary>
/// Unit tests for <see cref="AwayLockController"/>.
/// </summary>
public sealed class AwayLockControllerTests : IDisposable
{
    private readonly FakeTimeProvider _time = new();
    private readonly FakeInputSink _inputSink = new();
    private readonly FakeUserActivity _activity = new();
    private readonly AwayLockController _controller;
    private readonly Mat _room = CreateRoom();

    public AwayLockControllerTests()
    {
        AwayLockDetector detector = new(_time, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(10)) { Enabled = true };
        _controller = new AwayLockController(_inputSink, _activity, detector);
    }

    public void Dispose()
    {
        _room.Dispose();
    }

    [Fact]
    public void AnEmptyRoom_LocksThePcOnce()
    {
        Watch(TimeSpan.FromSeconds(80));

        Assert.True(_inputSink.IsWorkstationLocked);
        Assert.Equal(AwayState.Locked, _controller.Detector.State);
    }

    [Fact]
    public void AFace_KeepsThePcUnlocked()
    {
        Watch(TimeSpan.FromSeconds(300), face: new TrackedFace { MouthCenter = new Vector2(640, 400) });

        Assert.False(_inputSink.IsWorkstationLocked);
        Assert.Equal(AwayState.Present, _controller.Detector.State);
    }

    [Fact]
    public void AHand_KeepsThePcUnlocked()
    {
        Watch(TimeSpan.FromSeconds(300), hand: HandPoses.Create(HandPose.Fist));

        Assert.False(_inputSink.IsWorkstationLocked);
    }

    [Fact]
    public void TheMouse_KeepsThePcUnlocked()
    {
        _activity.IdleTime = TimeSpan.FromSeconds(3);

        Watch(TimeSpan.FromSeconds(300));

        Assert.False(_inputSink.IsWorkstationLocked);
        Assert.Equal(AwayState.Away, _controller.Detector.State);
    }

    // A black or covered camera does not prove that nobody is there
    [Fact]
    public void ACoveredCamera_KeepsThePcUnlocked()
    {
        using Mat black = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));

        Watch(TimeSpan.FromSeconds(300), frame: black);

        Assert.False(_inputSink.IsWorkstationLocked);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(3, false)]
    [InlineData(10, true)]
    [InlineData(40, true)]
    public void AnImageHasContent_WithEnoughContrast(int noise, bool hasContent)
    {
        using Mat frame = new(720, 1280, MatType.CV_8UC3, Scalar.All(100));
        for (int x = 0; x < 32; x += 2)
        {
            Cv2.Rectangle(frame, new Rect(x * 40, 0, 40, 720), Scalar.All(100 + 2 * noise), -1);
        }

        Assert.Equal(hasContent, AwayLockController.HasContent(frame));
        Assert.True(AwayLockController.HasContent(_room));
    }

    [Fact]
    public void TheCountdown_IsShownLarge()
    {
        Watch(TimeSpan.FromSeconds(59));
        using Mat before = _room.Clone();
        _controller.Render(new FrameContext(before, [], null));
        Assert.Equal(0, CountChanges(before));

        Watch(TimeSpan.FromSeconds(3));
        using Mat during = _room.Clone();
        _controller.Render(new FrameContext(during, [], null));

        Assert.True(CountChanges(during) > 50_000);
        Assert.Equal("Away lock (A): Locking in 9 s", _controller.GetStatusText()); // 8.1 s are left
        Assert.False(_controller.IsEngaged); // Other gestures stay free during the countdown

        _controller.Suspend();
        Assert.Equal(AwayState.Present, _controller.Detector.State);
    }

    [Fact]
    public void ItIsNoHandGesture()
    {
        Assert.Equal('A', _controller.Key);
        Assert.False(_controller.IsEngaged);
        Assert.True(_controller.WorksWhileAsleep);
        Assert.Equal(GesturePriority.Exclusive, _controller.Priority);
    }

    [Fact]
    public void TheStatus_ShowsEveryState()
    {
        Assert.Equal("Away lock (A): Ready (locks after 60 s away)", _controller.GetStatusText());
        Scalar ready = _controller.GetStatusColor();

        Watch(TimeSpan.FromSeconds(12));
        Assert.Equal("Away lock (A): Nobody there for 12 s", _controller.GetStatusText());

        Watch(TimeSpan.FromSeconds(50));
        Assert.NotEqual(ready, _controller.GetStatusColor());

        Watch(TimeSpan.FromSeconds(10));
        Assert.Equal("Away lock (A): Locked, waiting for you", _controller.GetStatusText());

        _controller.Suspend();
        Assert.Equal(AwayState.Locked, _controller.Detector.State);

        _controller.Enabled = false;
        Assert.False(_controller.Detector.Enabled);
        Assert.Equal("Away lock (A): OFF (press A)", _controller.GetStatusText());
        Assert.NotEqual(ready, _controller.GetStatusColor());
    }

    // A real room has edges and shades
    private static Mat CreateRoom()
    {
        Mat room = new(720, 1280, MatType.CV_8UC3, new Scalar(90, 110, 130));
        Cv2.Rectangle(room, new Rect(100, 300, 500, 420), new Scalar(40, 50, 60), -1);
        Cv2.Rectangle(room, new Rect(800, 80, 300, 200), new Scalar(220, 220, 210), -1);
        return room;
    }

    private void Watch(TimeSpan duration, TrackedFace? face = null, TrackedHand? hand = null, Mat? frame = null)
    {
        for (TimeSpan elapsed = TimeSpan.Zero; elapsed < duration; elapsed += TimeSpan.FromMilliseconds(100))
        {
            _time.Advance(TimeSpan.FromMilliseconds(100));
            _controller.Process(new FrameContext(frame ?? _room, hand == null ? [] : [hand], face));
        }
    }

    private int CountChanges(Mat image)
    {
        using Mat difference = new();
        Cv2.Absdiff(image, _room, difference);
        using Mat gray = difference.CvtColor(ColorConversionCodes.BGR2GRAY);
        return Cv2.CountNonZero(gray);
    }
}
