using System;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using NEXA.Application.Abstractions;
using NEXA.Domain.Gestures.Wake;
using NEXA.Infrastructure.Adapters.Display;
using NEXA.Tests.Fakes;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Host.Engine;

/// <summary>
/// Tests the icon next to the clock and the wake gesture in the real main loop.
/// </summary>
public sealed class StatusIndicatorTests
{
    [Fact]
    public void TheIcon_ShowsTheState_AndCanStopTheGestures()
    {
        using EngineHarness app = new();
        app.Vision.GetHands = _ => [HandPoses.Create(HandPose.Pointing)];

        // The keys are read more often than frames arrive, so each command is only chosen once
        int chosen = 0;
        app.Keyboard.GetKey = () =>
        {
            switch (app.Vision.ProcessedFrames)
            {
                case >= 10 when chosen == 0:
                case >= 60 when chosen == 1:
                    app.Indicator.Choose(StatusCommand.ToggleStop);
                    chosen++;
                    break;
                case >= 70 when chosen == 2:
                    app.Indicator.Choose(StatusCommand.Exit);
                    chosen++;
                    break;
            }

            return -1;
        };

        Assert.True(app.Run());

        Assert.Equal([NexaStatus.Active, NexaStatus.Stopped, NexaStatus.Active], app.Indicator.Shown);
        Assert.InRange(app.Vision.ProcessedFrames, 70, 72);
        Assert.Equal(0, app.Input.ClickCount); // The pointer never rested long enough without a stop
    }

    // While NEXA sleeps, even a resting pointer does not click. The open hand that wakes it triggers nothing either.
    [Fact]
    public void WithTheWakeGesture_NothingWorksUntilAnOpenHandIsHeldStill()
    {
        using EngineHarness app = new(configure: (services, h) =>
            services.AddSingleton(new WakeDetector(h.Time, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30))));
        int clicksWhileAsleep = -1;
        int clicksAfterWaking = -1;
        bool showsBanner = false;
        app.Vision.GetHands = frame => frame switch
        {
            <= 60 => [HandPoses.Create(HandPose.Pointing)],
            <= 100 => [HandPoses.Create(HandPose.Open)],
            _ => [HandPoses.Create(HandPose.Pointing)]
        };
        app.Keyboard.GetKey = () =>
        {
            switch (app.Vision.ProcessedFrames)
            {
                case 30:
                    showsBanner = ContainsColor(app.Display.LastImage!, new Scalar(235, 200, 120));
                    break;
                case 60:
                    clicksWhileAsleep = app.Input.ClickCount;
                    break;
                case 100:
                    clicksAfterWaking = app.Input.ClickCount;
                    break;
            }

            return app.Vision.ProcessedFrames >= 160 ? 'q' : -1;
        };

        app.Run();

        Assert.True(showsBanner, "The image does not show that NEXA sleeps.");
        Assert.False(ContainsColor(app.Display.LastImage!, new Scalar(235, 200, 120)));
        Assert.Equal(0, clicksWhileAsleep);
        Assert.Equal(0, clicksAfterWaking);
        Assert.Equal(1, app.Input.ClickCount);
        Assert.Equal([NexaStatus.Asleep, NexaStatus.Active], app.Indicator.Shown);
    }

    private static bool ContainsColor(Mat image, Scalar color)
    {
        using Mat mask = new();
        Cv2.InRange(image, color, color, mask);
        return Cv2.CountNonZero(mask) > 20;
    }

    [Fact]
    public void TheIcon_HasATextAndAColorForEveryState()
    {
        NexaStatus[] states = Enum.GetValues<NexaStatus>();

        Assert.Equal(states.Length, Array.ConvertAll(states, Win32TrayIcon.GetTooltip).Distinct().Count());
        Assert.Equal(states.Length, Array.ConvertAll(states, Win32TrayIcon.GetColor).Distinct().Count());
        Assert.Throws<ArgumentOutOfRangeException>(() => Win32TrayIcon.GetTooltip((NexaStatus)99));
    }

    [Theory]
    [InlineData(NexaStatus.Active)]
    [InlineData(NexaStatus.Stopped)]
    public void TheIcon_IsARoundDotInTheColorOfTheState(NexaStatus status)
    {
        byte[] pixels = Win32TrayIcon.CreatePixels(status);
        (byte red, byte green, byte blue) = Win32TrayIcon.GetColor(status);
        int center = (8 * 16 + 8) * 4;

        Assert.Equal(16 * 16 * 4, pixels.Length);
        Assert.Equal([blue, green, red, (byte)255], pixels[center..(center + 4)]);
        Assert.Equal(0, pixels[3]); // The corners are transparent

        // Windows expects colors that are already multiplied with the alpha value, also at the soft edge
        int edge = Array.FindIndex(pixels, value => value is > 0 and < 255) / 4 * 4;
        Assert.InRange(pixels[edge + 3], 1, 254);
        Assert.Equal(Math.Round(red * pixels[edge + 3] / 255.0), pixels[edge + 2], tolerance: 1);
    }

    // The real icon would appear next to the clock, so the tests only create it without showing it
    [Fact]
    public void TheRealIcon_ShowsNothingBeforeItIsUsed()
    {
        using Win32TrayIcon icon = new();

        Assert.Null(icon.ReadCommand());
    }
}
