using System;
using Microsoft.Extensions.Time.Testing;
using NEXA.Domain.Gestures.Wake;
using NEXA.Presentation.Overlays;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Presentation.Overlays;

/// <summary>
/// Tests how the sleeping state is shown.
/// </summary>
public sealed class WakeRendererTests : IDisposable
{
    private readonly FakeTimeProvider _time = new();
    private readonly Mat _frame = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));

    public void Dispose()
    {
        _frame.Dispose();
    }

    [Fact]
    public void WhileNexaSleeps_ABannerAndTheProgressAreShown()
    {
        WakeDetector wake = new(_time, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30));
        for (int i = 0; i < 20; i++)
        {
            _time.Advance(TimeSpan.FromMilliseconds(25));
            wake.Update([HandPoses.Create(HandPose.Open, 400, 300)]);
        }

        WakeRenderer.Render(_frame, wake);

        Assert.True(IsDrawn(new Rect(0, 680, 1280, 40)), "The banner is missing.");
        Assert.True(IsDrawn(new Rect(wake.HoldPosition!.Value.ToPixel().X - 50, wake.HoldPosition.Value.ToPixel().Y - 50, 100, 100)), "The ring is missing.");
    }

    [Fact]
    public void WhileNexaIsAwake_NothingIsShown()
    {
        WakeDetector wake = new(_time, TimeSpan.FromSeconds(0.3), TimeSpan.FromSeconds(30));
        for (int i = 0; i < 20; i++)
        {
            _time.Advance(TimeSpan.FromMilliseconds(25));
            wake.Update([HandPoses.Create(HandPose.Open)]);
        }

        WakeRenderer.Render(_frame, wake);

        Assert.True(wake.IsAwake);
        Assert.Equal(0, Cv2.CountNonZero(_frame.CvtColor(ColorConversionCodes.BGR2GRAY)));
    }

    private bool IsDrawn(Rect area)
    {
        using Mat part = new(_frame, area);
        using Mat gray = part.CvtColor(ColorConversionCodes.BGR2GRAY);
        return Cv2.CountNonZero(gray) > 100;
    }
}
