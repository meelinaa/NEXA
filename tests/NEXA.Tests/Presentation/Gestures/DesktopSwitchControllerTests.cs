using System;
using Microsoft.Extensions.Time.Testing;
using NEXA.Application.Abstractions;
using NEXA.Domain.Gestures.Desktop;
using NEXA.Domain.Tracking.Hand;
using NEXA.Presentation.Gestures.Desktop;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Presentation.Gestures;

/// <summary>
/// Unit tests for <see cref="DesktopSwitchController"/>.
/// </summary>
public sealed class DesktopSwitchControllerTests : IDisposable
{
    private readonly FakeTimeProvider _time = new();
    private readonly FakeInputSink _inputSink = new();
    private readonly DesktopSwitchController _controller;
    private readonly Mat _frame = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));

    public DesktopSwitchControllerTests()
    {
        _controller = new DesktopSwitchController(_inputSink, new DesktopSwipeDetector(_time));
    }

    public void Dispose()
    {
        _frame.Dispose();
    }

    [Theory]
    [InlineData(-30f, true)]
    [InlineData(30f, false)]
    public void ASwipe_SendsTheKeysForTheDesktop(float step, bool toTheRight)
    {
        Swipe(step);

        Assert.Equal([toTheRight], _inputSink.DesktopSwitches);
    }

    [Fact]
    public void AfterASwitch_AnArrowAndATextAppearForAMoment()
    {
        Render();
        Assert.Equal(0, Cv2.CountNonZero(_frame.CvtColor(ColorConversionCodes.BGR2GRAY)));

        Swipe(-30f);
        Render();
        Assert.True(Cv2.CountNonZero(_frame.CvtColor(ColorConversionCodes.BGR2GRAY)) > 100);

        // The arrow starts at the hand and points to the right, where the new desktop comes from
        int x = (int)_controller.Detector.LastPosition.X;
        int y = (int)_controller.Detector.LastPosition.Y;
        Assert.True(CountInRow(y, x + 10, x + 60) > 40);
        Assert.Equal(0, CountInRow(y, x - 100, x - 10));

        _frame.SetTo(Scalar.All(0));
        _time.Advance(TimeSpan.FromMilliseconds(600));
        Render();
        Assert.Equal(0, Cv2.CountNonZero(_frame.CvtColor(ColorConversionCodes.BGR2GRAY)));
    }

    [Fact]
    public void TheStatus_ShowsTheKeyAndTheState()
    {
        Assert.Equal('D', _controller.Key);
        Assert.Equal("Desktops (D): Ready (three fingers)", _controller.GetStatusText());

        _controller.Process(Context(HandPoses.Create(HandPose.ThreeFingers)));
        Assert.True(_controller.IsEngaged);
        Assert.Equal("Desktops (D): Swipe sideways", _controller.GetStatusText());

        _controller.Suspend();
        Assert.False(_controller.IsEngaged);

        _controller.Enabled = false;
        Assert.False(_controller.Detector.Enabled);
        Assert.Equal("Desktops (D): OFF (press D)", _controller.GetStatusText());
        Assert.NotEqual(_controller.GetStatusColor(), new DesktopSwitchController(_inputSink, new DesktopSwipeDetector(_time)).GetStatusColor());
    }

    private void Swipe(float step)
    {
        for (int i = 0; i < 6; i++)
        {
            _time.Advance(TimeSpan.FromMilliseconds(33));
            _controller.Process(Context(HandPoses.Create(HandPose.ThreeFingers, 700 + step * i)));
        }
    }

    private void Render()
    {
        _controller.Render(Context(null));
    }

    private int CountInRow(int y, int from, int to)
    {
        using Mat row = new(_frame, new Rect(from, y, to - from, 1));
        using Mat gray = row.CvtColor(ColorConversionCodes.BGR2GRAY);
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
