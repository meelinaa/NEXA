using System;
using Microsoft.Extensions.Time.Testing;
using NEXA.Application.Abstractions;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.Zoom;
using NEXA.Domain.Tracking.Hand;
using NEXA.Presentation.Gestures.Zoom;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Presentation.Gestures;

/// <summary>
/// Unit tests for <see cref="PinchZoomController"/>.
/// </summary>
public sealed class PinchZoomControllerTests : IDisposable
{
    private readonly FakeTimeProvider _time = new();
    private readonly FakeInputSink _inputSink = new();
    private readonly PinchZoomController _controller;
    private readonly Mat _frame = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));

    public PinchZoomControllerTests()
    {
        _controller = new PinchZoomController(_inputSink, new PinchZoomDetector(_time));
    }

    public void Dispose()
    {
        _frame.Dispose();
    }

    [Fact]
    public void MovingThePinchesApart_ZoomsIn_AndTogether_ZoomsOut()
    {
        Show(400, 800, frames: 8);
        Show(300, 900, frames: 1);
        Show(400, 800, frames: 1);

        Assert.Equal([2, -2], _inputSink.ZoomSteps);
        Assert.Equal(GesturePriority.TwoHands, _controller.Priority); // The pointer of the pinching hand must wait
    }

    [Fact]
    public void TwoStillPinches_SendNothing()
    {
        Show(400, 800, frames: 90);

        Assert.Empty(_inputSink.ZoomSteps);
    }

    [Fact]
    public void ALineConnectsBothPinches_AndTheZoomIsShown()
    {
        // The pinch points lie 89 pixels left of the hands, so the middle of the line is at 510/356
        Rect line = new(410, 345, 200, 25);
        Rect text = new(410, 300, 200, 40);

        Show(400, 800, frames: 2);
        _controller.Render(Context());
        int thinLine = CountIn(line);
        Assert.InRange(thinLine, 200, 800);
        Assert.Equal(0, CountIn(text)); // No text before the zoom starts

        Show(400, 800, frames: 6);
        Show(300, 900, frames: 1);
        _frame.SetTo(Scalar.All(0));
        _controller.Render(Context());

        Assert.Equal(2, _controller.Detector.TotalSteps);
        Assert.True(CountIn(line) > thinLine * 2);
        Assert.True(CountIn(text) > 300); // "ZOOM IN +2" above the line
    }

    [Fact]
    public void WithoutPinches_NothingIsDrawn()
    {
        Show(400, 800, frames: 8);
        _controller.Process(Context(HandPoses.Create(HandPose.Open, 400), HandPoses.Create(HandPose.Open, 800)));

        _controller.Render(Context());

        Assert.Equal(0, CountIn(new Rect(0, 0, 1280, 720)));
    }

    [Fact]
    public void TheStatus_ShowsTheKeyAndTheZoom()
    {
        Assert.Equal('Z', _controller.Key);
        Assert.Equal("Zoom (Z): Ready (pinch with both hands)", _controller.GetStatusText());
        Scalar ready = _controller.GetStatusColor();

        Show(400, 800, frames: 1);
        Assert.True(_controller.IsEngaged);
        Assert.Equal("Zoom (Z): Hold both pinches", _controller.GetStatusText());
        Assert.NotEqual(ready, _controller.GetStatusColor());

        Show(400, 800, frames: 7);
        Show(300, 900, frames: 1);
        Assert.Equal("Zoom (Z): Zooming (+2)", _controller.GetStatusText());
        Show(350, 850, frames: 1);
        Assert.Equal("Zoom (Z): Zooming (+1)", _controller.GetStatusText());
        Show(450, 750, frames: 1);
        Assert.Equal("Zoom (Z): Zooming (-1)", _controller.GetStatusText());

        _controller.Suspend();
        Assert.False(_controller.IsEngaged);
        Assert.False(_controller.Detector.IsZooming);

        _controller.Enabled = false;
        Assert.False(_controller.Detector.Enabled);
        Assert.Equal("Zoom (Z): OFF (press Z)", _controller.GetStatusText());
        Assert.NotEqual(ready, _controller.GetStatusColor());
    }

    private void Show(float left, float right, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            _time.Advance(TimeSpan.FromMilliseconds(33));
            _controller.Process(Context(HandPoses.Create(HandPose.Pinch, left), HandPoses.Create(HandPose.Pinch, right)));
        }
    }

    private int CountIn(Rect area)
    {
        using Mat part = new(_frame, area);
        using Mat gray = part.CvtColor(ColorConversionCodes.BGR2GRAY);
        return Cv2.CountNonZero(gray);
    }

    private FrameContext Context(params TrackedHand[] hands)
    {
        return new FrameContext(_frame, [.. hands], null);
    }
}
