using System;
using System.Linq;
using NEXA.Application.Abstractions;
using NEXA.Presentation.Gestures.Drawing;
using NEXA.Presentation.Overlays;
using NEXA.Tests.Fakes;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Presentation.Gestures;

/// <summary>
/// Tests the drawing mode together with all other gestures.
/// </summary>
public sealed class DrawingControllerTests : IDisposable
{
    private readonly GestureSimulator _simulator = new();
    private readonly DrawingController _controller;

    public DrawingControllerTests()
    {
        _controller = _simulator.Controllers.ExtraGestures.OfType<DrawingController>().Single();
    }

    public void Dispose()
    {
        _simulator.Dispose();
    }

    [Fact]
    public void TheDrawingMode_IsOffByDefault_SoAPinchClicks()
    {
        Assert.False(_controller.Enabled);

        Pinch(frames: 4);

        Assert.Empty(_controller.Drawing.Lines);
        Assert.Equal(1, _simulator.Input.ClickCount);
    }

    // While drawing, the pinch draws instead of clicking or dragging
    [Fact]
    public void InTheDrawingMode_APinchDraws_AndNothingIsClicked()
    {
        _controller.Enabled = true;

        Pinch(frames: 30);

        Assert.Single(_controller.Drawing.Lines);
        Assert.True(_controller.Drawing.Lines[0].Count > 20);
        Assert.Equal((0, 0), (_simulator.Input.ClickCount, _simulator.Input.PressCount));
        Assert.Equal("Drawing", _simulator.ActiveGesture);
    }

    [Fact]
    public void TheLines_AreMappedToTheScreenLikeThePointer()
    {
        _controller.Enabled = true;
        Pinch(frames: 10);

        (int X, int Y)[] line = [.. Assert.Single(_controller.GetScreenLines())];

        Assert.Equal(_controller.Drawing.Lines[0].Count, line.Length);
        Assert.True(line[^1].X > line[0].X); // The hand moved to the right
        System.Numerics.Vector2 first = _controller.Drawing.Lines[0][0];
        (double x, double y) = _simulator.Controllers.Mouse.Detector.MapToScreen(first.X, first.Y, 1280, 720);
        Assert.Equal(((int)Math.Round(x), (int)Math.Round(y)), line[0]);
    }

    // The drawing is shown on the desktop, even if the other feedback there is switched off
    [Fact]
    public void TheDrawing_IsShownOnTheDesktop()
    {
        FakeDesktopOverlay overlay = new();
        NEXA.Engine.DesktopFeedback feedback = new(overlay, _simulator.Controllers, _simulator.EmergencyStop, _simulator.Input);
        _controller.Enabled = true;
        Pinch(frames: 10);

        feedback.Update();

        Assert.Contains(feedback.Build(), shape => shape.Value is DesktopLine { Thickness: 5 });
        Assert.NotNull(Assert.Single(overlay.Shown));

        _controller.Enabled = false;
        Assert.DoesNotContain(feedback.Build(), shape => shape.Value is DesktopLine);
    }

    [Fact]
    public void TheCameraImage_ShowsTheLines()
    {
        using Mat frame = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));
        _controller.Enabled = true;
        Pinch(frames: 10);

        _controller.Render(new FrameContext(frame, [], null));

        Assert.True(Cv2.CountNonZero(frame.CvtColor(ColorConversionCodes.BGR2GRAY)) > 200);
    }

    [Fact]
    public void TheStatus_ShowsTheMode()
    {
        Assert.Equal('Y', _controller.Key);
        Assert.Equal("Drawing (Y): OFF (press Y)", _controller.GetStatusText());
        Scalar off = _controller.GetStatusColor();

        _controller.Enabled = true;
        _simulator.ShowFor(0.2, HandPoses.Create(HandPose.Pointing, 600));
        _simulator.ShowFor(0.2, HandPoses.Create(HandPose.PointingPinch, 600));
        Assert.Equal("Drawing (Y): Drawing", _controller.GetStatusText());
        Assert.NotEqual(off, _controller.GetStatusColor());

        _simulator.ShowFrame(HandPoses.Create(HandPose.Pointing, 600));
        Assert.Equal("Drawing (Y): On (pinch draws, open hand erases), 1 lines", _controller.GetStatusText());

        _controller.Suspend();
        Assert.False(_controller.IsEngaged);
    }

    private void Pinch(int frames)
    {
        _simulator.ShowFor(0.4, HandPoses.Create(HandPose.Pointing, 600));
        for (int i = 0; i < frames; i++)
        {
            _simulator.ShowFrame(HandPoses.Create(HandPose.PointingPinch, 600 + 5 * i));
        }

        _simulator.ShowFor(0.2, HandPoses.Create(HandPose.Pointing, 600 + 5 * frames));
    }
}
