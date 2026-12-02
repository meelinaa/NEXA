using System;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.Mouse;
using NEXA.Presentation.Gestures.Mouse;
using NEXA.Presentation.Overlays;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Presentation.Gestures;

/// <summary>
/// Tests the feedback of the pinch buttons in <see cref="MouseFeedbackRenderer"/>.
/// </summary>
public sealed class MouseFeedbackRendererTests : IDisposable
{
    private readonly FakeTimeProvider _time = new();
    private readonly PinchButtonDetector _buttons;
    private readonly Mat _frame = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));

    public MouseFeedbackRendererTests()
    {
        _buttons = new PinchButtonDetector(_time);
    }

    public void Dispose()
    {
        _frame.Dispose();
    }

    [Fact]
    public void WhileThePinchIsHeld_ARingFillsUp()
    {
        Show(HandPose.PointingPinch, frames: 3);
        int ring = Render(new Rect(-25, -25, 50, 50));

        Show(HandPose.PointingPinch, frames: 4);
        int fuller = Render(new Rect(-25, -25, 50, 50));

        Assert.InRange(ring, 30, 600);
        Assert.True(fuller > ring);
        Assert.Equal(0, Render(new Rect(-5, -5, 10, 10))); // A ring, not a dot
    }

    [Fact]
    public void WhileDragging_AFilledDotAndTheWordDragAreShown()
    {
        Show(HandPose.PointingPinch, frames: 15);
        Assert.True(_buttons.IsDragging);

        Assert.Equal(100, Render(new Rect(-5, -5, 10, 10)));
        Assert.True(Render(new Rect(20, -15, 60, 25)) > 50);
    }

    [Fact]
    public void AfterAClick_ItsNameIsShownForAMoment()
    {
        Show(HandPose.PointingPinch, frames: 2);
        Show(HandPose.Pointing, frames: 1);
        Assert.Equal(MouseButtonAction.Click, _buttons.LastAction);

        Assert.True(Render(new Rect(-40, -60, 90, 40)) > 50);

        _time.Advance(TimeSpan.FromMilliseconds(400));
        Assert.Equal(0, Render(new Rect(-640, -360, 1280, 720)));
    }

    private void Show(HandPose pose, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            _time.Advance(TimeSpan.FromMilliseconds(30));
            _buttons.Update(HandPoses.Create(pose));
        }
    }

    // Counts the drawn pixels in an area around the pinch point
    private int Render(Rect around)
    {
        _frame.SetTo(Scalar.All(0));
        MouseFeedbackRenderer.RenderButtons(_frame, _buttons);
        OpenCvSharp.Point center = _buttons.PinchPoint.ToPixel();
        Rect area = new Rect(center.X + around.X, center.Y + around.Y, around.Width, around.Height)
            .Intersect(new Rect(0, 0, _frame.Width, _frame.Height));
        using Mat part = new(_frame, area);
        using Mat gray = part.CvtColor(ColorConversionCodes.BGR2GRAY);
        return Cv2.CountNonZero(gray);
    }
}
