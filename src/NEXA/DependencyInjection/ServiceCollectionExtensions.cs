using System;
using Microsoft.Extensions.DependencyInjection;
using NEXA.Application.Configuration;
using NEXA.Application.Pipeline;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures;
using NEXA.Domain.Gestures.Arbitration;
using NEXA.Domain.Gestures.CircleUndo;
using NEXA.Domain.Gestures.HearNoEvil;
using NEXA.Domain.Gestures.Lock;
using NEXA.Domain.Gestures.MonitorThrow;
using NEXA.Domain.Gestures.Mouse;
using NEXA.Domain.Gestures.Scroll;
using NEXA.Domain.Gestures.ShhhMute;
using NEXA.Domain.Gestures.TwoHand;
using NEXA.Domain.Gestures.VirtualObject;
using NEXA.Domain.Gestures.Volume;
using NEXA.Domain.Gestures.WindowGrab;
using NEXA.Engine;
using NEXA.Infrastructure.Adapters.Capture;
using NEXA.Infrastructure.Adapters.Display;
using NEXA.Infrastructure.Adapters.Output;
using NEXA.Infrastructure.Vision;
using NEXA.Infrastructure.Vision.Face;
using NEXA.Infrastructure.Vision.Hand;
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

namespace NEXA.DependencyInjection;

/// <summary>
/// Service collection extension methods for registering all NEXA pipeline components, adapters, controllers, and renderers in the Dependency Injection container.
/// <para>
/// <b>What it is:</b> IoC service registration configurator for the NEXA architecture.
/// </para>
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers all core NEXA services, adapters, controllers, renderers, and the main execution engine.
    /// </summary>
    /// <param name="services">The service collection to register with.</param>
    /// <param name="configuration">The checked application settings.</param>
    /// <param name="showDemoObject">Whether to show the virtual test object for demonstrations.</param>
    /// <returns>The same service collection for method chaining.</returns>
    public static IServiceCollection AddNexaServices(
        this IServiceCollection services,
        NexaConfiguration configuration,
        bool showDemoObject = false)
    {
        GestureOptions gestures = configuration.Gestures;

        // 0. Configuration, Time & Pipeline Channels
        services.AddSingleton(configuration);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<FrameProcessingPipeline>();
        services.AddSingleton<IGestureArbitrator, GestureArbitrator>();

        // 1. Output Sinks & Interop Adapters
        services.AddSingleton<IInputSink, Win32InputSink>();
        services.AddSingleton<IAudioSink, Win32AudioSink>();
        services.AddSingleton<IScreenshotSink, Win32ScreenshotSink>();
        services.AddSingleton<OpenCvFrameSource>();
        services.AddSingleton<RemoteStreamFrameSource>();
        services.AddSingleton(sp => new SwitchableFrameSource(
            sp.GetRequiredService<OpenCvFrameSource>(),
            sp.GetRequiredService<RemoteStreamFrameSource>()));
        services.AddSingleton<IFrameSource>(sp => sp.GetRequiredService<SwitchableFrameSource>());
        services.AddSingleton<IDisplaySink, OpenCvDisplaySink>();
        services.AddSingleton<IKeyboardEventSource, OpenCvKeyboardEventSource>();

        // 2. Vision Models & Trackers
        services.AddSingleton(sp => new HandTracker(configuration.Tracking, configuration.Filtering, sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton(sp => new FaceTracker(configuration.Tracking, sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IVisionPipeline, AsyncVisionPipeline>();

        // 3. Renderers & Visualizers
        services.AddSingleton<HandMeshRenderer>();
        services.AddSingleton<FaceMeshRenderer>();
        services.AddSingleton<HudRenderer>();
        services.AddSingleton<VirtualObjectRenderer>();
        services.AddSingleton<MouseFeedbackRenderer>();
        services.AddSingleton<ScrollFeedbackRenderer>();
        services.AddSingleton<VolumeFeedbackRenderer>();
        services.AddSingleton<LockSequenceRenderer>();
        services.AddSingleton<CircleUndoRenderer>();
        services.AddSingleton<ShhhMuteRenderer>();
        services.AddSingleton<HearNoEvilRenderer>();
        services.AddSingleton<MonitorThrowRenderer>();
        services.AddSingleton<WindowGrabRenderer>();
        services.AddSingleton<TwoHandGestureRenderer>();

        // 4. Domain Engines & Detectors
        services.AddSingleton(sp => CreateScreenMapper(sp, gestures));
        services.AddSingleton(sp =>
        {
            ScreenCoordinateMapper mapper = sp.GetRequiredService<ScreenCoordinateMapper>();
            DwellClickDetector detector = new(mapper, sp.GetRequiredService<TimeProvider>());
            detector.DwellState.RequiredDwellSeconds = gestures.DwellClickMilliseconds / 1000.0;
            detector.DwellState.DwellRadiusPx = gestures.DwellRadiusPixels;
            return detector;
        });
        services.AddSingleton(sp =>
        {
            ScreenCoordinateMapper mapper = sp.GetRequiredService<ScreenCoordinateMapper>();
            return new WindowGrabDetector(mapper.ScreenWidth, mapper.ScreenHeight, mapper, time: sp.GetRequiredService<TimeProvider>());
        });

        // The window has its own resize detector. If it shared one with the test object, they would affect each other.
        services.AddSingleton(sp => new WindowResizeCoordinator(
            sp.GetRequiredService<IInputSink>(),
            new WindowResizeDetector { Deadzone = gestures.ResizeDeadzonePercent }));
        services.AddSingleton<ScrollDetector>();
        services.AddSingleton<VolumeDetector>();
        services.AddSingleton<LockSequenceDetector>();
        services.AddSingleton(sp => new CircleUndoDetector(sp.GetRequiredService<TimeProvider>())
        {
            TriggerAngleThresholdDeg = gestures.UndoRotationThresholdDegrees
        });
        services.AddSingleton<ShhhMuteDetector>();
        services.AddSingleton<HearNoEvilDetector>();
        services.AddSingleton<MonitorThrowDetector>();
        services.AddSingleton<TwoHandGestureDetector>();
        services.AddSingleton<TwoHandActionExecutor>();

        // 5. Domain Controllers
        services.AddSingleton<MouseController>();
        services.AddSingleton<ScrollController>();
        services.AddSingleton<VolumeController>();
        services.AddSingleton<LockSequenceController>();
        services.AddSingleton<CircleUndoController>();
        services.AddSingleton<ShhhMuteController>();
        services.AddSingleton<HearNoEvilController>();
        services.AddSingleton<MonitorThrowController>();
        services.AddSingleton<TwoHandGestureController>();
        services.AddSingleton<WindowGrabController>();

        // The test object is only a demonstration. Without it, the bundle leaves it out.
        if (showDemoObject)
        {
            services.AddSingleton<VirtualObjectGrabEngine>();
            services.AddSingleton<VirtualObjectController>();
        }

        // 6. Application Loop, Hotkey Dispatcher & Controller Bundle
        services.AddSingleton<KeyboardCommandHandler>();
        services.AddSingleton<NexaControllerBundle>();
        services.AddSingleton<NexaEngine>(sp =>
        {
            return new NexaEngine(
                sp.GetRequiredService<HandTracker>(),
                sp.GetRequiredService<FaceTracker>(),
                sp.GetRequiredService<IInputSink>(),
                sp.GetRequiredService<IAudioSink>(),
                sp.GetRequiredService<IScreenshotSink>(),
                sp.GetRequiredService<HandMeshRenderer>(),
                sp.GetRequiredService<FaceMeshRenderer>(),
                sp.GetRequiredService<NexaControllerBundle>(),
                sp.GetRequiredService<HudRenderer>(),
                sp.GetRequiredService<KeyboardCommandHandler>(),
                sp.GetRequiredService<IFrameSource>(),
                sp.GetRequiredService<IDisplaySink>(),
                sp.GetRequiredService<IKeyboardEventSource>(),
                sp.GetRequiredService<IVisionPipeline>(),
                sp.GetRequiredService<IGestureArbitrator>(),
                configuration.Camera
            );
        });

        return services;
    }

    private static ScreenCoordinateMapper CreateScreenMapper(IServiceProvider services, GestureOptions gestures)
    {
        (int width, int height) = services.GetRequiredService<IInputSink>().GetScreenResolution();
        return new ScreenCoordinateMapper(width, height, gestures.ScreenComfortMarginPercent);
    }
}
