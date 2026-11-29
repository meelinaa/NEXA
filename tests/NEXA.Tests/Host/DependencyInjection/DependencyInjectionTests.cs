using Microsoft.Extensions.DependencyInjection;
using NEXA.Application.Configuration;
using NEXA.DependencyInjection;
using NEXA.Domain.Abstractions;
using NEXA.Engine;
using NEXA.Infrastructure.Adapters.Capture;
using NEXA.Infrastructure.Vision.Face;
using NEXA.Presentation.Gestures.CircleUndo;
using NEXA.Presentation.Gestures.HearNoEvil;
using NEXA.Presentation.Gestures.Lock;
using NEXA.Presentation.Gestures.MonitorThrow;
using NEXA.Presentation.Gestures.Mouse;
using NEXA.Presentation.Gestures.Scroll;
using NEXA.Presentation.Gestures.ShhhMute;
using NEXA.Presentation.Gestures.TwoHand;
using NEXA.Presentation.Gestures.VirtualObject;
using NEXA.Presentation.Gestures.Volume;
using NEXA.Presentation.Gestures.WindowGrab;
using NEXA.Presentation.Overlays;
using NEXA.Tests.Fakes;
using Xunit;

namespace NEXA.Tests.Host.DependencyInjection;

/// <summary>
/// Unit tests validating that the Dependency Injection container correctly registers and resolves all components.
/// </summary>
public class DependencyInjectionTests
{
    [Fact]
    public void ServiceCollection_RegistersAndResolvesAllNexaComponents()
    {
        using ServiceProvider provider = BuildProviderWithFakes();

        // 1. Verify Sinks & Adapters
        IInputSink inputSink = provider.GetRequiredService<IInputSink>();
        Assert.NotNull(inputSink);

        IAudioSink audioSink = provider.GetRequiredService<IAudioSink>();
        Assert.NotNull(audioSink);

        IScreenshotSink screenshotSink = provider.GetRequiredService<IScreenshotSink>();
        Assert.NotNull(screenshotSink);

        // 2. Verify Face Tracker & Renderers
        FaceTracker faceTracker = provider.GetRequiredService<FaceTracker>();
        Assert.NotNull(faceTracker);

        HandMeshRenderer handRenderer = provider.GetRequiredService<HandMeshRenderer>();
        Assert.NotNull(handRenderer);

        FaceMeshRenderer faceRenderer = provider.GetRequiredService<FaceMeshRenderer>();
        Assert.NotNull(faceRenderer);

        HudRenderer hudRenderer = provider.GetRequiredService<HudRenderer>();
        Assert.NotNull(hudRenderer);

        // 3. Verify Domain Controllers
        MouseController mouseController = provider.GetRequiredService<MouseController>();
        Assert.NotNull(mouseController);

        ScrollController scrollController = provider.GetRequiredService<ScrollController>();
        Assert.NotNull(scrollController);

        VolumeController volumeController = provider.GetRequiredService<VolumeController>();
        Assert.NotNull(volumeController);

        WindowGrabController windowGrabController = provider.GetRequiredService<WindowGrabController>();
        Assert.NotNull(windowGrabController);

        TwoHandGestureController twoHandController = provider.GetRequiredService<TwoHandGestureController>();
        Assert.NotNull(twoHandController);

        MonitorThrowController monitorThrowController = provider.GetRequiredService<MonitorThrowController>();
        Assert.NotNull(monitorThrowController);

        LockSequenceController lockController = provider.GetRequiredService<LockSequenceController>();
        Assert.NotNull(lockController);

        CircleUndoController circleUndoController = provider.GetRequiredService<CircleUndoController>();
        Assert.NotNull(circleUndoController);

        ShhhMuteController shhhMuteController = provider.GetRequiredService<ShhhMuteController>();
        Assert.NotNull(shhhMuteController);

        HearNoEvilController hearNoEvilController = provider.GetRequiredService<HearNoEvilController>();
        Assert.NotNull(hearNoEvilController);

        Assert.Null(provider.GetService<VirtualObjectController>());
        Assert.Null(provider.GetRequiredService<NexaControllerBundle>().VirtualObject);

        // 4. Verify Frame Sources & Engine
        SwitchableFrameSource switchableSource = provider.GetRequiredService<SwitchableFrameSource>();
        Assert.NotNull(switchableSource);

        IFrameSource frameSource = provider.GetRequiredService<IFrameSource>();
        Assert.NotNull(frameSource);
        Assert.Same(switchableSource, frameSource);

        NexaEngine engine = provider.GetRequiredService<NexaEngine>();
        Assert.NotNull(engine);

        // 5. Verify Command Handler
        KeyboardCommandHandler commandHandler = provider.GetRequiredService<KeyboardCommandHandler>();
        Assert.NotNull(commandHandler);
    }

    // Uses the same validation as Program.cs, which reports services that cannot be created.
    [Fact]
    public void ServiceCollection_HasNoServiceThatCannotBeCreated()
    {
        ServiceCollection services = new();
        services.AddNexaServices(new NexaConfiguration());

        using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });
    }

    [Fact]
    public void WithDemoOption_TheTestObjectIsShown()
    {
        using ServiceProvider provider = BuildProviderWithFakes(showDemoObject: true);

        Assert.NotNull(provider.GetRequiredService<NexaControllerBundle>().VirtualObject);
    }

    // With a shared detector, changing the size of the test object also affected the window.
    [Fact]
    public void WindowAndTestObject_HaveSeparateResizeDetectors()
    {
        using ServiceProvider provider = BuildProviderWithFakes(showDemoObject: true);
        NexaControllerBundle bundle = provider.GetRequiredService<NexaControllerBundle>();

        Assert.NotSame(bundle.WindowGrab.ResizeDetector, bundle.VirtualObject!.ResizeDetector);
    }

    [Fact]
    public void Settings_ReachTheDetectors()
    {
        NexaConfiguration configuration = new();
        configuration.Gestures.DwellClickMilliseconds = 1234;
        configuration.Gestures.DwellRadiusPixels = 55f;
        configuration.Gestures.ResizeDeadzonePercent = 0.1;
        configuration.Gestures.UndoRotationThresholdDegrees = 60.0;
        configuration.Gestures.ScreenComfortMarginPercent = 0.25f;

        using ServiceProvider provider = BuildProviderWithFakes(configuration);
        NexaControllerBundle bundle = provider.GetRequiredService<NexaControllerBundle>();

        Assert.Equal(1.234, bundle.Mouse.DwellState.RequiredDwellSeconds, 6);
        Assert.Equal(55.0, bundle.Mouse.DwellState.DwellRadiusPx);
        Assert.Equal(0.1, bundle.WindowGrab.ResizeDetector.Deadzone);
        Assert.Equal(60.0, bundle.CircleUndo.Detector.TriggerAngleThresholdDeg);

        // With a margin of 25%, 320 of 1280 pixels are already the left edge of the screen.
        Assert.Equal(0.0, bundle.Mouse.Detector.MapToScreen(320, 360, 1280, 720).screenX, 3);
        Assert.Equal(0.0, bundle.WindowGrab.Detector.MapToScreen(320, 360, 1280, 720).screenX, 3);
        Assert.True(bundle.Mouse.Detector.MapToScreen(330, 360, 1280, 720).screenX > 0);
    }

    // The fakes replace the adapters that would access the sound devices, the mouse and the screen.
    private static ServiceProvider BuildProviderWithFakes(NexaConfiguration? configuration = null, bool showDemoObject = false)
    {
        ServiceCollection services = new();
        services.AddNexaServices(configuration ?? new NexaConfiguration(), showDemoObject);
        services.AddSingleton<IInputSink, FakeInputSink>();
        services.AddSingleton<IAudioSink, FakeAudioSink>();
        services.AddSingleton<IScreenshotSink, FakeScreenshotSink>();

        return services.BuildServiceProvider();
    }
}
