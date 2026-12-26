using System;
using System.Drawing;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using NEXA.Application.Abstractions;
using NEXA.Application.Configuration;
using NEXA.Application.Gestures;
using NEXA.DependencyInjection;
using NEXA.Domain.Abstractions;
using NEXA.Engine;
using NEXA.Presentation.Gestures.AwayLock;
using NEXA.Presentation.Overlays;
using NEXA.Startup;
using NEXA.Tests.Fakes;
using NEXA.TestSupport;
using Xunit;
using Rect = OpenCvSharp.Rect;

namespace NEXA.Tests.Host.Engine;

/// <summary>
/// Tests which feedback appears directly on the desktop.
/// </summary>
public sealed class DesktopFeedbackTests : IDisposable
{
    private readonly GestureSimulator _simulator = new();
    private readonly FakeDesktopOverlay _overlay = new();
    private readonly DesktopFeedback _feedback;

    public DesktopFeedbackTests()
    {
        _simulator.Input.Monitors = [new Rectangle(0, 0, 1920, 1080)];
        _feedback = new DesktopFeedback(_overlay, _simulator.Controllers, _simulator.EmergencyStop, _simulator.Input) { Enabled = true };
    }

    public void Dispose()
    {
        _simulator.Dispose();
    }

    [Fact]
    public void WithoutAGesture_NothingIsShown()
    {
        _feedback.Update();

        Assert.Empty(_feedback.Build());
        Assert.Empty(_overlay.Shown);
    }

    [Fact]
    public void TheDwellClick_ShowsARingAtThePointer()
    {
        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.Pointing, 600));

        DesktopRing ring = Assert.IsType<DesktopRing>(Assert.Single(_feedback.Build()).Value);

        Assert.Equal(_simulator.Controllers.Mouse.CursorPosition, (ring.X, ring.Y));
        Assert.InRange(ring.Progress, 0.1f, 0.9f);
    }

    [Fact]
    public void AClick_ShowsItsName()
    {
        _simulator.ShowFor(0.4, HandPoses.Create(HandPose.Pointing, 600));
        _simulator.ShowFor(0.12, HandPoses.Create(HandPose.PointingPinch, 600));
        _simulator.ShowFrame(HandPoses.Create(HandPose.Pointing, 600));

        Assert.Contains(_feedback.Build(), shape => shape.Value is DesktopLabel { Text: "CLICK" });
    }

    [Fact]
    public void AHeldPinch_ShowsARingThatFillsUp()
    {
        _simulator.ShowFor(0.4, HandPoses.Create(HandPose.Pointing, 600));
        _simulator.ShowFor(0.2, HandPoses.Create(HandPose.PointingPinch, 600));

        DesktopRing ring = Assert.IsType<DesktopRing>(Assert.Single(_feedback.Build()).Value);
        Assert.Equal(20, ring.Radius);
        Assert.InRange(ring.Progress, 0.3f, 0.8f);
    }

    // The name of a click only stays for a moment
    [Fact]
    public void TheNameOfAClick_DisappearsAfterAMoment()
    {
        _simulator.ShowFor(0.4, HandPoses.Create(HandPose.Pointing, 600));
        _simulator.ShowFor(0.12, HandPoses.Create(HandPose.PointingPinch, 600));
        _simulator.ShowFor(0.7, HandPoses.Create(HandPose.Pointing, 600));

        Assert.DoesNotContain(_feedback.Build(), shape => shape.Value is DesktopLabel);
    }

    [Fact]
    public void TheCountdownOfTheAwayLock_IsShownLarge()
    {
        AwayLockController away = _simulator.Controllers.ExtraGestures.OfType<AwayLockController>().Single();
        away.Enabled = true;
        away.Detector.Update(someoneVisible: false, imageHasContent: true, TimeSpan.FromHours(1));
        _simulator.Time.Advance(TimeSpan.FromSeconds(0.5));
        for (int i = 0; i < 130; i++)
        {
            _simulator.Time.Advance(TimeSpan.FromSeconds(0.5));
            away.Detector.Update(someoneVisible: false, imageHasContent: true, TimeSpan.FromHours(1));
        }

        Assert.Contains(_feedback.Build(), shape => shape.Value is DesktopLabel { Text: "LOCKING IN 5 S", X: 960, Y: 540 });
    }

    [Fact]
    public void Dragging_ShowsADotAtThePointer()
    {
        _simulator.ShowFor(0.4, HandPoses.Create(HandPose.Pointing, 600));
        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.PointingPinch, 600));

        Assert.Contains(_feedback.Build(), shape => shape.Value is DesktopDot);
        Assert.Contains(_feedback.Build(), shape => shape.Value is DesktopLabel { Text: "DRAG" });
    }

    [Fact]
    public void ADesktopSwitch_ShowsAnArrowInTheMiddleOfTheScreen()
    {
        for (int i = 0; i < 8; i++)
        {
            _simulator.ShowFrame(HandPoses.Create(HandPose.ThreeFingers, 700 - 30 * i));
        }

        DesktopArrow arrow = Assert.IsType<DesktopArrow>(_feedback.Build().First(shape => shape.Value is DesktopArrow).Value);
        Assert.Equal((960, 540, true), (arrow.X, arrow.Y, arrow.ToTheRight));
        Assert.Contains(_feedback.Build(), shape => shape.Value is DesktopLabel { Text: "DESKTOP ON THE RIGHT" });
    }

    [Fact]
    public void ANewTitle_IsShownInTheMiddleOfTheScreen()
    {
        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.ThumbsUp, rotation: 90));

        Assert.Contains(_feedback.Build(), shape => shape.Value is DesktopLabel { Text: "NEXT TITLE >>", X: 960, Y: 540 });
    }

    [Fact]
    public void TheZoom_IsShownInTheMiddleOfTheScreen()
    {
        _simulator.ShowFor(0.4, HandPoses.Create(HandPose.Pinch, 500), HandPoses.Create(HandPose.Pinch, 800));
        _simulator.ShowFrame(HandPoses.Create(HandPose.Pinch, 400), HandPoses.Create(HandPose.Pinch, 900));

        Assert.Contains(_feedback.Build(), shape => shape.Value is DesktopLabel { Text: "ZOOM IN +2", X: 960, Y: 540 });
    }

    [Fact]
    public void TheEmergencyStop_IsShownAtTheTop()
    {
        _simulator.EmergencyStop.Activate();

        DesktopLabel label = Assert.IsType<DesktopLabel>(Assert.Single(_feedback.Build()).Value);

        Assert.Equal((960, 60), (label.X, label.Y));
        Assert.Contains("STOPPED", label.Text);
    }

    [Fact]
    public void TheWindow_IsOnlyUpdatedWhileThereIsSomethingToShow_AndThenHidden()
    {
        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.Pointing, 600));
        _feedback.Update();
        Rect shown = Assert.IsType<Rect>(Assert.Single(_overlay.Shown));
        Assert.Equal((shown.Width, shown.Height), (_overlay.LastImage!.Width, _overlay.LastImage.Height));

        _simulator.ShowFor(1);
        _feedback.Update();
        _feedback.Update();

        Assert.Equal([shown, null], _overlay.Shown);
    }

    [Fact]
    public void SwitchedOff_NothingIsShown()
    {
        _feedback.Enabled = false;
        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.Pointing, 600));

        _feedback.Update();

        Assert.Empty(_overlay.Shown);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheSetting_SwitchesTheFeedbackOn(bool isOn)
    {
        NexaConfiguration configuration = new();
        configuration.Gestures.ShowFeedbackOnDesktop = isOn;
        ServiceCollection services = new();
        services.AddNexaServices(configuration, CommandLineOptions.Parse([]));
        services.AddSingleton<IDesktopOverlay>(_overlay);
        services.AddSingleton<IInputSink>(new FakeInputSink());

        using ServiceProvider provider = services.BuildServiceProvider();

        Assert.Equal(isOn, provider.GetRequiredService<DesktopFeedback>().Enabled);
    }
}
