using System;
using System.Drawing;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.MonitorThrow;
using NEXA.Presentation.Gestures.MonitorThrow;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Presentation.Gestures;

/// <summary>
/// Unit tests for <see cref="MonitorThrowController"/>.
/// </summary>
public class MonitorThrowControllerTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly FakeInputSink _inputSink = new();
    private readonly MonitorThrowController _controller;

    public MonitorThrowControllerTests()
    {
        _controller = new MonitorThrowController(_inputSink, new MonitorThrowDetector(_time));
    }

    // The arrow used to appear even if the window could not be moved, for example with only one monitor.
    [Fact]
    public void TheArrow_OnlyAppearsIfTheWindowWasMoved()
    {
        Throw();
        Assert.True(IsArrowVisible());

        _time.Advance(MonitorThrowState.CooldownDuration);
        _inputSink.Monitors = [new Rectangle(0, 0, 1920, 1080)];
        Throw();
        Assert.False(IsArrowVisible());
    }

    private void Throw()
    {
        Assert.False(_controller.State.InCooldown);
        for (int i = 0; i < 5; i++)
        {
            _time.Advance(TimeSpan.FromMilliseconds(33));
            _controller.Update(HandPoses.Create(HandPose.EdgeOn, 400 + 40 * i));
        }

        Assert.True(_controller.State.InCooldown); // The gesture was recognized
    }

    private bool IsArrowVisible()
    {
        using Mat frame = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));
        _controller.RenderFeedback(frame, hand: null);
        return Cv2.Norm(frame) > 0;
    }
}
