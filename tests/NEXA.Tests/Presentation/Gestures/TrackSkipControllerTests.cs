using System;
using Microsoft.Extensions.Time.Testing;
using NEXA.Application.Abstractions;
using NEXA.Domain.Gestures.Media;
using NEXA.Domain.Tracking.Hand;
using NEXA.Presentation.Gestures.Media;
using NEXA.Presentation.Overlays;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Presentation.Gestures;

/// <summary>
/// Unit tests for <see cref="TrackSkipController"/>.
/// </summary>
public sealed class TrackSkipControllerTests : IDisposable
{
    private readonly FakeTimeProvider _time = new();
    private readonly FakeInputSink _inputSink = new();
    private readonly TrackSkipController _controller;
    private readonly Mat _frame = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));

    public TrackSkipControllerTests()
    {
        _controller = new TrackSkipController(_inputSink, new TrackSkipDetector(_time));
    }

    public void Dispose()
    {
        _frame.Dispose();
    }

    [Theory]
    [InlineData(90.0, true)]
    [InlineData(-90.0, false)]
    public void ATiltedThumb_SendsTheMediaKey(double rotation, bool next)
    {
        Hold(rotation, frames: 30);

        Assert.Equal([next], _inputSink.TrackSkips);
    }

    [Fact]
    public void WhileTheThumbIsHeld_ARingFillsUp()
    {
        Hold(90, frames: 5);
        _controller.Render(Context(null));
        int ring = CountAround(_controller.Detector.ThumbTip.ToPixel(), 40);

        Hold(90, frames: 3);
        _frame.SetTo(Scalar.All(0));
        _controller.Render(Context(null));

        Assert.InRange(ring, 100, 900);
        Assert.True(CountAround(_controller.Detector.ThumbTip.ToPixel(), 40) > ring);
        Assert.Empty(_inputSink.TrackSkips);
    }

    // The symbol of the media key appears on the side of the new title, and then disappears
    [Theory]
    [InlineData(90.0, 1)]
    [InlineData(-90.0, -1)]
    public void AfterAChange_TheSymbolAppearsForAMoment(double rotation, int side)
    {
        Hold(rotation, frames: 12);
        _frame.SetTo(Scalar.All(0));
        _controller.Render(Context(null));

        OpenCvSharp.Point tip = _controller.Detector.ThumbTip.ToPixel();
        Assert.True(CountIn(new Rect(tip.X + side * 60 - 30, tip.Y - 15, 60, 30)) > 300);
        Assert.Equal(0, CountIn(new Rect(tip.X - side * 60 - 30, tip.Y - 15, 60, 30)));
        Assert.True(CountIn(new Rect(tip.X - 100, tip.Y - 60, 200, 25)) > 100); // The text above the thumb

        _time.Advance(TimeSpan.FromMilliseconds(700));
        _frame.SetTo(Scalar.All(0));
        _controller.Render(Context(null));
        Assert.Equal(0, CountIn(new Rect(0, 0, 1280, 720)));
    }

    [Fact]
    public void TheStatus_ShowsTheKeyAndTheDirection()
    {
        Assert.Equal('N', _controller.Key);
        Assert.Equal("Titles (N): Ready (thumb to the side)", _controller.GetStatusText());
        Scalar ready = _controller.GetStatusColor();

        Hold(90, frames: 1);
        Assert.True(_controller.IsEngaged);
        Assert.Equal("Titles (N): Next title", _controller.GetStatusText());
        Assert.NotEqual(ready, _controller.GetStatusColor());

        Hold(-90, frames: 1);
        Assert.Equal("Titles (N): Previous title", _controller.GetStatusText());

        _controller.Suspend();
        Assert.False(_controller.IsEngaged);

        _controller.Enabled = false;
        Assert.False(_controller.Detector.Enabled);
        Assert.Equal("Titles (N): OFF (press N)", _controller.GetStatusText());
        Assert.NotEqual(ready, _controller.GetStatusColor());
    }

    private void Hold(double rotation, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            _time.Advance(TimeSpan.FromMilliseconds(33));
            _controller.Process(Context(HandPoses.Create(HandPose.ThumbsUp, rotation: rotation)));
        }
    }

    private int CountAround(OpenCvSharp.Point center, int radius)
    {
        return CountIn(new Rect(center.X - radius, center.Y - radius, 2 * radius, 2 * radius));
    }

    private int CountIn(Rect area)
    {
        using Mat part = new(_frame, area);
        using Mat gray = part.CvtColor(ColorConversionCodes.BGR2GRAY);
        return Cv2.CountNonZero(gray);
    }

    private FrameContext Context(TrackedHand? hand)
    {
        if (hand != null)
        {
            hand.IsPrimary = true;
        }

        return new FrameContext(_frame, hand == null ? [] : [hand], null);
    }
}
