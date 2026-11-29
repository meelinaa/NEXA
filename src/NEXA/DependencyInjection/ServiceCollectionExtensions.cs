using System;
using Microsoft.Extensions.DependencyInjection;
using NEXA.Application.Abstractions;
using NEXA.Application.Configuration;
using NEXA.Application.Gestures;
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
using NEXA.Infrastructure.Adapters.Capture.Phone;
using NEXA.Infrastructure.Adapters.Display;
using NEXA.Infrastructure.Adapters.Input;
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
using NEXA.Startup;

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
    /// <param name="startOptions">Optional start options. The webcam is used by default.</param>
    /// <returns>The same service collection for method chaining.</returns>
    public static IServiceCollection AddNexaServices(
        this IServiceCollection services,
        NexaConfiguration configuration,
        CommandLineOptions? startOptions = null)
    {
        startOptions ??= new CommandLineOptions();
        GestureOptions gestures = configuration.Gestures;

        // 0. Configuration & Time
        services.AddSingleton(configuration);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IGestureArbitrator, GestureArbitrator>();

        // 1. Output Sinks & Interop Adapters
        services.AddSingleton<IInputSink, Win32InputSink>();
        services.AddSingleton<IAudioSink, Win32AudioSink>();
        services.AddSingleton<IScreenshotSink, Win32ScreenshotSink>();
        services.AddSingleton(sp => CreateFrameSource(startOptions, configuration.Camera, sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IDisplaySink, OpenCvDisplaySink>();
        services.AddSingleton<IKeyboardEventSource, Win32KeyboardEventSource>();
        services.AddSingleton<IGlobalHotkey, Win32GlobalHotkey>();

        // 2. Vision Models & Trackers
        services.AddSingleton(sp => new HandTracker(configuration.Tracking, configuration.Filtering, sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton(sp => new FaceTracker(configuration.Tracking, sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IVisionPipeline, ParallelVisionPipeline>();

        // 3. Renderers & Visualizers
        services.AddSingleton<HandMeshRenderer>();
        services.AddSingleton<FaceMeshRenderer>();
        services.AddSingleton<HudRenderer>();
        services.AddSingleton<WaitingScreenRenderer>();
        services.AddSingleton<EmergencyStopRenderer>();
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
        if (startOptions.ShowDemoObject)
        {
            services.AddSingleton<VirtualObjectGrabEngine>();
            services.AddSingleton<VirtualObjectController>();
        }

        // 6. Application Loop, Hotkey Dispatcher & Controller Bundle
        services.AddSingleton<EmergencyStop>();
        services.AddSingleton<KeyboardCommandHandler>();
        services.AddSingleton<NexaControllerBundle>();
        services.AddSingleton(sp => new GestureCoordinator(
            sp.GetRequiredService<NexaControllerBundle>().Gestures,
            sp.GetRequiredService<IGestureArbitrator>(),
            sp.GetRequiredService<EmergencyStop>(),
            sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<OverlayRenderer>();
        services.AddSingleton<NexaEngine>();

        return services;
    }

    private static IFrameSource CreateFrameSource(CommandLineOptions startOptions, CameraOptions camera, TimeProvider time)
    {
        if (startOptions.StreamUrl != null)
        {
            return VideoCaptureFrameSource.ForStream(startOptions.StreamUrl, time);
        }

        // The receiver for the phone camera only starts when the user asks for it
        if (startOptions.UseSmartphone)
        {
            return new PhoneCameraFrameSource();
        }

        return VideoCaptureFrameSource.ForWebcam(startOptions.CameraIndex ?? camera.DeviceIndex, camera, time);
    }

    private static ScreenCoordinateMapper CreateScreenMapper(IServiceProvider services, GestureOptions gestures)
    {
        (int width, int height) = services.GetRequiredService<IInputSink>().GetScreenResolution();
        return new ScreenCoordinateMapper(width, height, gestures.ScreenComfortMarginPercent);
    }
}
