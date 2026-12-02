using System;
using System.Linq;
using NEXA.Application.Abstractions;
using NEXA.Presentation.Gestures.Head;
using NEXA.Tests.Fakes;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Presentation.Gestures;

/// <summary>
/// Tests the control with the head and the eyes together with all other gestures.
/// </summary>
public sealed class HeadControllerTests : IDisposable
{
    private readonly GestureSimulator _simulator = new();
    private readonly HeadController _controller;

    public HeadControllerTests()
    {
        _controller = _simulator.Controllers.ExtraGestures.OfType<HeadController>().Single();
        _simulator.Input.Monitors = [new System.Drawing.Rectangle(0, 0, 1920, 1080)];
    }

    public void Dispose()
    {
        _simulator.Dispose();
    }

    [Fact]
    public void TheHeadControl_IsOffByDefault()
    {
        _simulator.Face = FacePoses.Create(turn: 0.1f);

        _simulator.ShowFor(2);

        Assert.False(_controller.Enabled);
        Assert.Equal(0, _simulator.Input.CursorMoveCount);
        Assert.Equal("Head (3): OFF (press 3)", _controller.GetStatusText());
    }

    [Fact]
    public void TurningTheHead_MovesThePointer_AndALongBlinkClicks()
    {
        _controller.Enabled = true;
        _simulator.Face = FacePoses.Create();
        _simulator.ShowFor(1);
        Assert.Equal((960, 540), (_simulator.Input.CursorX, _simulator.Input.CursorY));
        Assert.Equal("Head (3): On (turn the head, close the eyes to click)", _controller.GetStatusText());

        _simulator.Face = FacePoses.Create(turn: 0.12f);
        _simulator.ShowFor(1);
        Assert.InRange(_simulator.Input.CursorX, 1900, 1919);

        _simulator.Face = FacePoses.Create(turn: 0.12f, eyes: 0.05f);
        _simulator.ShowFor(0.7);
        _simulator.Face = FacePoses.Create(turn: 0.12f);
        _simulator.ShowFor(0.3);

        Assert.Equal(1, _simulator.Input.ClickCount);
    }

    [Fact]
    public void NormalBlinking_DoesNotClick()
    {
        _controller.Enabled = true;
        for (int i = 0; i < 20; i++)
        {
            _simulator.Face = FacePoses.Create(eyes: 0.3f);
            _simulator.ShowFor(1);
            _simulator.Face = FacePoses.Create(eyes: 0.05f);
            _simulator.ShowFor(0.2);
        }

        Assert.Equal(0, _simulator.Input.ClickCount);
    }

    // Each start measures the middle again, because the user may sit differently now
    [Fact]
    public void SwitchingOnAgain_MeasuresTheMiddleAgain()
    {
        _controller.Enabled = true;
        _simulator.Face = FacePoses.Create();
        _simulator.ShowFor(1);

        _controller.Enabled = false;
        _controller.Enabled = true;

        Assert.False(_controller.Head.IsCentered);
        Assert.Equal("Head (3): Look straight ahead", _controller.GetStatusText());
    }

    [Fact]
    public void TheCameraImage_ShowsTheDirectionOfTheHead()
    {
        using Mat frame = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));
        FrameContext context = new(frame, [], FacePoses.Create(turn: 0.1f));
        _controller.Render(context);
        Assert.Equal(0, Cv2.CountNonZero(frame.CvtColor(ColorConversionCodes.BGR2GRAY)));

        _controller.Enabled = true;
        _controller.Render(context);

        Assert.True(Cv2.CountNonZero(frame.CvtColor(ColorConversionCodes.BGR2GRAY)) > 300);
        Assert.Equal('3', _controller.Key);

        // The arrow starts at the nose and points to the turned side
        using Mat arrow = new(frame, new Rect(670, 296, 40, 9));
        Assert.True(Cv2.CountNonZero(arrow.CvtColor(ColorConversionCodes.BGR2GRAY)) > 60);
    }
}
