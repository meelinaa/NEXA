using System;
using System.Linq;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.Presentation;
using NEXA.Presentation.Gestures.Presentation;
using NEXA.Presentation.Overlays;
using NEXA.Tests.Fakes;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Presentation.Gestures;

/// <summary>
/// Tests the presentation mode together with all other gestures.
/// </summary>
public sealed class PresentationControllerTests : IDisposable
{
    private readonly GestureSimulator _simulator = new();
    private readonly PresentationController _controller;

    public PresentationControllerTests()
    {
        _controller = _simulator.Controllers.ExtraGestures.OfType<PresentationController>().Single();
        _simulator.Foreground.ProcessName = "POWERPNT";
    }

    public void Dispose()
    {
        _simulator.Dispose();
    }

    [Theory]
    [InlineData(-40f, "Right")]
    [InlineData(40f, "Left")]
    public void InAPresentation_ASwipeChangesTheSlide(float step, string key)
    {
        Swipe(step);

        Assert.Equal([KeyCombination.Parse(key)], _simulator.Input.SentKeys);
        Assert.Equal(0, _simulator.Input.TotalScrollDelta);
    }

    [Fact]
    public void InAPresentation_AHeldFistBlacksOutTheSlide()
    {
        _simulator.ShowFor(1.5, HandPoses.Create(HandPose.Fist, 500));

        Assert.Equal([KeyCombination.Parse("B")], _simulator.Input.SentKeys);
        Assert.True(_controller.Detector.IsBlackedOut);
        Assert.False(_simulator.Controllers.WindowGrab.State.IsGrabbed);
    }

    // The pointing finger shows a light dot instead of moving the pointer
    [Fact]
    public void InAPresentation_ThePointingFingerShowsALightDot()
    {
        _simulator.ShowFor(2, HandPoses.Create(HandPose.Pointing, 600));

        Assert.NotNull(_controller.LightDotOnScreen);
        Assert.InRange(_simulator.Input.CursorMoveCount, 0, 1);
        Assert.Equal(0, _simulator.Input.ClickCount);
        Assert.Equal("Presentation", _simulator.ActiveGesture);
    }

    [Fact]
    public void WithoutAPresentation_TheGesturesWorkAsBefore()
    {
        _simulator.Foreground.ProcessName = "notepad";

        Swipe(-40f);
        _simulator.ShowFor(2, HandPoses.Create(HandPose.Pointing, 600));

        Assert.Empty(_simulator.Input.SentKeys);
        Assert.False(_controller.IsActive);
        Assert.Null(_controller.LightDotOnScreen);
        Assert.True(_simulator.Input.CursorMoveCount > 30);
    }

    [Theory]
    [InlineData("POWERPNT.EXE")]
    [InlineData("powerpnt")]
    public void TheProgramName_MayEndWithExe(string app)
    {
        _simulator.Foreground.ProcessName = app;

        Swipe(-40f);

        Assert.True(_controller.IsActive);
    }

    // Without a hand, the presentation blocks nothing, so that locking the PC when nobody is there still works
    [Fact]
    public void WithoutAHand_ThePresentationBlocksNothing()
    {
        _simulator.ShowFor(0.5);

        Assert.True(_controller.IsActive);
        Assert.Null(_simulator.ActiveGesture);
    }

    [Fact]
    public void AnUnknownProgram_IsNoPresentation_EvenWithAnEmptyName()
    {
        PresentationController controller = new(
            _simulator.Input, new NEXA.Domain.Gestures.Presentation.SlideDetector(_simulator.Time),
            new NEXA.Domain.Gestures.ScreenCoordinateMapper(new NEXA.Domain.Gestures.ScreenLayout(() => _simulator.Input.Monitors, false, _simulator.Time)),
            new FakeForegroundApp(), ["POWERPNT", " ", ""]);

        using Mat frame = new(720, 1280, MatType.CV_8UC3);
        controller.Process(new NEXA.Application.Abstractions.FrameContext(frame, [], null));

        Assert.False(controller.IsActive);
    }

    [Fact]
    public void LibreOffice_CountsAsAPresentationToo()
    {
        _simulator.Foreground.ProcessName = "soffice.bin";

        Swipe(-40f);

        Assert.True(_controller.IsActive);
        Assert.Single(_simulator.Input.SentKeys);
    }

    [Fact]
    public void TheStatus_ShowsTheMode()
    {
        Assert.Equal('I', _controller.Key);
        _simulator.Foreground.ProcessName = "notepad";
        _simulator.ShowFrame();
        Assert.Equal("Slides (I): Waiting for a presentation", _controller.GetStatusText());
        OpenCvSharp.Scalar waiting = _controller.GetStatusColor();

        _simulator.Foreground.ProcessName = "POWERPNT";
        _simulator.ShowFrame();
        Assert.Equal("Slides (I): Presenting (swipe, point, fist)", _controller.GetStatusText());
        Assert.NotEqual(waiting, _controller.GetStatusColor());

        _simulator.ShowFor(1, HandPoses.Create(HandPose.Fist));
        Assert.Equal("Slides (I): Slide hidden (hold a fist)", _controller.GetStatusText());

        _controller.Enabled = false;
        _simulator.ShowFrame();
        Assert.False(_controller.IsActive);
        Assert.Equal("Slides (I): OFF (press I)", _controller.GetStatusText());
    }

    [Fact]
    public void TheCameraImage_ShowsTheModeAndTheChange()
    {
        using Mat frame = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));
        _controller.Render(new NEXA.Application.Abstractions.FrameContext(frame, [], null));
        Assert.Equal(0, Cv2.CountNonZero(frame.CvtColor(ColorConversionCodes.BGR2GRAY)));

        Swipe(-40f);
        _controller.Render(new NEXA.Application.Abstractions.FrameContext(frame, [], null));

        using Mat corner = new(frame, new Rect(1080, 680, 200, 40));
        using Mat middle = new(frame, new Rect(340, 320, 600, 60));
        Assert.True(Cv2.CountNonZero(corner.CvtColor(ColorConversionCodes.BGR2GRAY)) > 50); // "PRESENTATION"
        Assert.True(Cv2.CountNonZero(middle.CvtColor(ColorConversionCodes.BGR2GRAY)) > 200); // "NEXT SLIDE"
        Assert.Equal(SlideAction.Next, _controller.Detector.LastAction);
    }

    [Fact]
    public void TheLightDot_IsShownOnTheDesktop_EvenIfTheOtherFeedbackIsOff()
    {
        FakeDesktopOverlay overlay = new();
        NEXA.Engine.DesktopFeedback feedback = new(overlay, _simulator.Controllers, _simulator.EmergencyStop, _simulator.Input);
        _simulator.ShowFor(1, HandPoses.Create(HandPose.Pointing, 600));

        feedback.Update();

        DesktopDot dot = Assert.IsType<DesktopDot>(Assert.Single(feedback.Build(), shape => shape.Value is DesktopDot).Value);
        Assert.Equal(_controller.LightDotOnScreen, (dot.X, dot.Y));
        Assert.NotNull(Assert.Single(overlay.Shown));
    }

    private void Swipe(float step)
    {
        _simulator.ShowFor(0.4, HandPoses.Create(HandPose.Open, 640));
        for (int i = 1; i <= 8; i++)
        {
            _simulator.ShowFrame(HandPoses.Create(HandPose.Open, 640 + step * i));
        }

        _simulator.ShowFor(0.3, HandPoses.Create(HandPose.Open, 640 + step * 8));
    }
}
