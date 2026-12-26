using System;
using System.IO;
using Microsoft.Extensions.DependencyInjection;
using NEXA.Application.Abstractions;
using NEXA.Application.Configuration;
using NEXA.Application.Gestures;
using NEXA.Application.Practice;
using NEXA.Application.Profiles;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Calibration;
using NEXA.Domain.Filter;
using NEXA.Domain.Gestures;
using NEXA.Domain.Gestures.Arbitration;
using NEXA.Domain.Gestures.AwayLock;
using NEXA.Domain.Gestures.Brightness;
using NEXA.Domain.Gestures.CircleUndo;
using NEXA.Domain.Gestures.Custom;
using NEXA.Domain.Gestures.Desktop;
using NEXA.Domain.Gestures.Drawing;
using NEXA.Domain.Gestures.Head;
using NEXA.Domain.Gestures.HearNoEvil;
using NEXA.Domain.Gestures.Lock;
using NEXA.Domain.Gestures.Media;
using NEXA.Domain.Gestures.MonitorThrow;
using NEXA.Domain.Gestures.Mouse;
using NEXA.Domain.Gestures.Obs;
using NEXA.Domain.Gestures.Presentation;
using NEXA.Domain.Gestures.Scroll;
using NEXA.Domain.Gestures.ShhhMute;
using NEXA.Domain.Gestures.SmartHome;
using NEXA.Domain.Gestures.TwoHand;
using NEXA.Domain.Gestures.VirtualObject;
using NEXA.Domain.Gestures.Volume;
using NEXA.Domain.Gestures.Wake;
using NEXA.Domain.Gestures.WindowGrab;
using NEXA.Domain.Gestures.Zoom;
using NEXA.Domain.Profiles;
using NEXA.Engine;
using NEXA.Infrastructure.Adapters.Capture;
using NEXA.Infrastructure.Adapters.Display;
using NEXA.Infrastructure.Adapters.Input;
using NEXA.Infrastructure.Adapters.Obs;
using NEXA.Infrastructure.Adapters.Output;
using NEXA.Infrastructure.Adapters.Output.Brightness;
using NEXA.Infrastructure.Adapters.SmartHome;
using NEXA.Infrastructure.Calibration;
using NEXA.Infrastructure.CustomGestures;
using NEXA.Infrastructure.Practice;
using NEXA.Infrastructure.Recording;
using NEXA.Infrastructure.Vision;
using NEXA.Infrastructure.Vision.Face;
using NEXA.Infrastructure.Vision.Hand;
using NEXA.Presentation.Gestures.AwayLock;
using NEXA.Presentation.Gestures.Brightness;
using NEXA.Presentation.Gestures.Calibration;
using NEXA.Presentation.Gestures.CircleUndo;
using NEXA.Presentation.Gestures.Custom;
using NEXA.Presentation.Gestures.Desktop;
using NEXA.Presentation.Gestures.Drawing;
using NEXA.Presentation.Gestures.Head;
using NEXA.Presentation.Gestures.HearNoEvil;
using NEXA.Presentation.Gestures.Lock;
using NEXA.Presentation.Gestures.Media;
using NEXA.Presentation.Gestures.MonitorThrow;
using NEXA.Presentation.Gestures.Mouse;
using NEXA.Presentation.Gestures.Obs;
using NEXA.Presentation.Gestures.Plugins;
using NEXA.Presentation.Gestures.Presentation;
using NEXA.Presentation.Gestures.Scroll;
using NEXA.Presentation.Gestures.ShhhMute;
using NEXA.Presentation.Gestures.SmartHome;
using NEXA.Presentation.Gestures.TwoHand;
using NEXA.Presentation.Gestures.VirtualObject;
using NEXA.Presentation.Gestures.Volume;
using NEXA.Presentation.Gestures.WindowGrab;
using NEXA.Presentation.Gestures.Zoom;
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

        // 1. Output Sinks & Interop Adapters. With profiles, some actions send the keys of the program in front.
        services.AddSingleton<IForegroundApp, Win32ForegroundApp>();
        services.AddSingleton(sp => new ProfileSelector(sp.GetRequiredService<IForegroundApp>(), CreateProfiles(configuration)));
        services.AddSingleton<Win32InputSink>();
        services.AddSingleton<IInputSink>(sp => new PracticeInputSink(configuration.Profiles.Count == 0
            ? sp.GetRequiredService<Win32InputSink>()
            : new ProfileInputSink(sp.GetRequiredService<Win32InputSink>(), sp.GetRequiredService<ProfileSelector>())));
        services.AddSingleton<IPracticeStore>(_ => new JsonPracticeStore());
        services.AddSingleton<ICustomGestureStore>(_ => new JsonCustomGestureStore());
        services.AddSingleton<IProgramLauncher, ShellProgramLauncher>();
        services.AddSingleton<IUserActivity, Win32UserActivity>();
        services.AddSingleton<IBrightnessSink>(_ => new BrightnessWorker(new WindowsBrightnessBackend()));
        services.AddSingleton<ICalibrationStore>(_ => new JsonCalibrationStore());
        services.AddSingleton<IAudioSink, Win32AudioSink>();
        services.AddSingleton<IScreenshotSink, Win32ScreenshotSink>();
        services.AddSingleton(sp => CreateFrameSource(sp, startOptions.Source, configuration.Camera));
        services.AddSingleton<IDisplaySink, OpenCvDisplaySink>();
        services.AddSingleton<IKeyboardEventSource, Win32KeyboardEventSource>();
        services.AddSingleton<IGlobalHotkey, Win32GlobalHotkey>();
        services.AddSingleton<IStatusIndicator, Win32TrayIcon>();
        services.AddSingleton<IDesktopOverlay, Win32DesktopOverlay>();
        services.AddSingleton<ICredentialStore, WindowsCredentialStore>();
        services.AddSingleton(sp => CreateSmartHome(configuration.SmartHome, sp.GetRequiredService<ICredentialStore>()));
        services.AddSingleton<ISceneSwitcher>(sp => string.IsNullOrWhiteSpace(configuration.Obs.Host)
            ? new NoObs()
            : new ObsSceneSwitcher(
                new Uri($"ws://{configuration.Obs.Host}:{configuration.Obs.Port}"),
                sp.GetRequiredService<ICredentialStore>().Read(configuration.Obs.CredentialName)?.Password));

        // 2. Vision Models & Trackers
        services.AddSingleton(sp => new HandTracker(configuration.Tracking, configuration.Filtering, sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton(sp => new FaceTracker(configuration.Tracking, sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<ParallelVisionPipeline>();
        AddRecording(services, startOptions);

        // 3. Renderers & Visualizers
        services.AddSingleton<HandMeshRenderer>();
        services.AddSingleton<FaceMeshRenderer>();
        services.AddSingleton<HudRenderer>();

        // 4. Domain Engines & Detectors
        services.AddSingleton(sp => new ScreenLayout(
            sp.GetRequiredService<IInputSink>().GetMonitors,
            gestures.UseAllMonitors,
            sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton(sp => new ScreenCoordinateMapper(sp.GetRequiredService<ScreenLayout>(), gestures.ScreenComfortMarginPercent));
        services.AddSingleton(sp =>
        {
            ScreenCoordinateMapper mapper = sp.GetRequiredService<ScreenCoordinateMapper>();
            TimeProvider time = sp.GetRequiredService<TimeProvider>();
            MotionPredictor? predictor = configuration.Filtering.PredictionMilliseconds > 0
                ? new MotionPredictor(time, TimeSpan.FromMilliseconds(configuration.Filtering.PredictionMilliseconds))
                : null;
            DwellClickDetector detector = new(mapper, time, predictor);
            detector.DwellState.RequiredDwellSeconds = gestures.DwellClickMilliseconds / 1000.0;
            detector.DwellState.DwellRadiusPx = gestures.DwellRadiusPixels;
            return detector;
        });
        services.AddSingleton(sp => new WindowGrabDetector(
            sp.GetRequiredService<ScreenLayout>(),
            sp.GetRequiredService<ScreenCoordinateMapper>(),
            time: sp.GetRequiredService<TimeProvider>()));

        // The window has its own resize detector. If it shared one with the test object, they would affect each other.
        services.AddSingleton(sp => new WindowResizeCoordinator(
            sp.GetRequiredService<ScreenLayout>(),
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
        services.AddSingleton(sp => new PinchButtonDetector(sp.GetRequiredService<TimeProvider>()));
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
        if (gestures.RequireWakeGesture)
        {
            services.AddSingleton(sp => new WakeDetector(
                sp.GetRequiredService<TimeProvider>(), TimeSpan.FromSeconds(gestures.WakeHoldSeconds), TimeSpan.FromSeconds(gestures.SleepAfterSeconds)));
        }

        services.AddSingleton<KeyboardCommandHandler>();
        services.AddSingleton<NexaControllerBundle>();
        services.AddSingleton(sp => new GestureCoordinator(
            sp.GetRequiredService<NexaControllerBundle>().Gestures,
            sp.GetRequiredService<IGestureArbitrator>(),
            sp.GetRequiredService<EmergencyStop>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetService<WakeDetector>(),
            GetCheckedProfiles(sp, configuration)));
        services.AddSingleton<ISwitchableGesture>(sp => new DesktopSwitchController(
            sp.GetRequiredService<IInputSink>(), new DesktopSwipeDetector(sp.GetRequiredService<TimeProvider>())));
        services.AddSingleton<ISwitchableGesture>(sp => new TrackSkipController(
            sp.GetRequiredService<IInputSink>(), new TrackSkipDetector(sp.GetRequiredService<TimeProvider>())));
        services.AddSingleton<ISwitchableGesture>(sp => new PinchZoomController(
            sp.GetRequiredService<IInputSink>(), new PinchZoomDetector(sp.GetRequiredService<TimeProvider>())));
        services.AddSingleton<ISwitchableGesture>(sp => new PluginController(
            PluginLoader.Load(Path.Combine(AppContext.BaseDirectory, "plugins")),
            sp.GetRequiredService<IInputSink>(),
            sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<ISwitchableGesture>(sp => new ObsController(
            sp.GetRequiredService<ISceneSwitcher>(),
            new FingerCountDetector(sp.GetRequiredService<TimeProvider>()) { Enabled = configuration.Obs.Enabled },
            configuration.Obs.GetScenes()));
        services.AddSingleton<ISwitchableGesture>(sp => new SmartHomeController(
            sp.GetRequiredService<ISmartHomeSink>(),
            new LightGestureDetector(sp.GetRequiredService<TimeProvider>()) { Enabled = configuration.SmartHome.Enabled }));
        services.AddSingleton<ISwitchableGesture>(sp => new CustomGestureController(
            sp.GetRequiredService<IInputSink>(),
            sp.GetRequiredService<IProgramLauncher>(),
            sp.GetRequiredService<ICustomGestureStore>(),
            new CustomGestureDetector(sp.GetRequiredService<TimeProvider>()),
            sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<ISwitchableGesture>(sp => new HeadController(
            sp.GetRequiredService<IInputSink>(),
            new HeadPointer(sp.GetRequiredService<TimeProvider>()),
            new BlinkClickDetector(sp.GetRequiredService<TimeProvider>())));
        services.AddSingleton<ISwitchableGesture>(sp => new CalibrationController(
            new CalibrationSession(sp.GetRequiredService<TimeProvider>()),
            sp.GetRequiredService<ICalibrationStore>(),
            sp.GetRequiredService<DwellClickDetector>()));
        services.AddSingleton<ISwitchableGesture>(sp => new BrightnessController(
            sp.GetRequiredService<IBrightnessSink>(),
            new BrightnessDetector(sp.GetRequiredService<TimeProvider>()),
            sp.GetRequiredService<VolumeDetector>()));
        services.AddSingleton<ISwitchableGesture>(sp => new DrawingController(
            new AirDrawing(sp.GetRequiredService<TimeProvider>()),
            sp.GetRequiredService<ScreenCoordinateMapper>()));
        services.AddSingleton<ISwitchableGesture>(sp => new PresentationController(
            sp.GetRequiredService<IInputSink>(),
            new SlideDetector(sp.GetRequiredService<TimeProvider>()),
            sp.GetRequiredService<ScreenCoordinateMapper>(),
            sp.GetRequiredService<IForegroundApp>(),
            gestures.PresentationApps.Split(',')));
        services.AddSingleton<ISwitchableGesture>(sp => new AwayLockController(
            sp.GetRequiredService<IInputSink>(),
            sp.GetRequiredService<IUserActivity>(),
            new AwayLockDetector(
                sp.GetRequiredService<TimeProvider>(),
                TimeSpan.FromSeconds(gestures.AwaySeconds),
                TimeSpan.FromSeconds(gestures.LockCountdownSeconds))
            {
                Enabled = gestures.LockWhenAway
            }));
        services.AddSingleton(sp => new DesktopFeedback(
            sp.GetRequiredService<IDesktopOverlay>(),
            sp.GetRequiredService<NexaControllerBundle>(),
            sp.GetRequiredService<EmergencyStop>(),
            sp.GetRequiredService<IInputSink>())
        {
            Enabled = gestures.ShowFeedbackOnDesktop
        });
        services.AddSingleton(sp => new PracticeCoach(
            sp.GetRequiredService<NexaControllerBundle>(),
            sp.GetRequiredService<IInputSink>(),
            sp.GetRequiredService<IPracticeStore>(),
            sp.GetRequiredService<TimeProvider>()));
        // Only the app itself replaces this store with the file, so that tests never write into the profile of the user
        services.AddSingleton<IFunctionSwitchStore, MemoryFunctionSwitchStore>();
        services.AddSingleton(sp => new FunctionSwitches(
            sp.GetRequiredService<NexaControllerBundle>(),
            sp.GetRequiredService<IFunctionSwitchStore>(),
            sp.GetRequiredService<DesktopFeedback>()));
        services.AddSingleton(sp => new LiveSettings(
            AppContext.BaseDirectory,
            sp.GetRequiredService<ICalibrationStore>(),
            sp.GetRequiredService<IGestureArbitrator>(),
            sp.GetRequiredService<DwellClickDetector>(),
            sp.GetRequiredService<ScreenCoordinateMapper>(),
            sp.GetRequiredService<NexaControllerBundle>(),
            sp.GetRequiredService<DesktopFeedback>(),
            sp.GetRequiredService<FunctionSwitches>(),
            gestures));
        services.AddSingleton<OverlayRenderer>();
        services.AddSingleton<NexaEngine>();

        return services;
    }

    /// <summary>
    /// Turns the checked settings into profiles.
    /// </summary>
    /// <param name="configuration">The checked settings.</param>
    /// <returns>One profile for each program.</returns>
    internal static IEnumerable<AppProfile> CreateProfiles(NexaConfiguration configuration)
    {
        return configuration.Profiles.Select(profile => new AppProfile(
            profile.App,
            profile.Off,
            profile.Keys.ToDictionary(pair => pair.Key, pair => KeyCombination.Parse(pair.Value))));
    }

    // A misspelled gesture would otherwise silently switch nothing off
    private static ProfileSelector? GetCheckedProfiles(IServiceProvider services, NexaConfiguration configuration)
    {
        if (configuration.Profiles.Count == 0)
        {
            return null;
        }

        ProfileSelector selector = services.GetRequiredService<ProfileSelector>();
        HashSet<string> names = [.. services.GetRequiredService<NexaControllerBundle>().Gestures.Select(gesture => gesture.Name)];
        foreach (ProfileOptions profile in configuration.Profiles)
        {
            string? unknown = profile.Off.FirstOrDefault(name => !names.Contains(name));
            if (unknown != null)
            {
                throw new InvalidOperationException(
                    $"The profile for {profile.App} switches off the unknown gesture '{unknown}'. Known gestures: {string.Join(", ", names.Order())}.");
            }
        }

        return selector;
    }

    // Without a server, NEXA never opens a connection. The password stays in the Windows Credential Manager.
    private static ISmartHomeSink CreateSmartHome(SmartHomeOptions options, ICredentialStore credentials)
    {
        return string.IsNullOrWhiteSpace(options.Host)
            ? new NoSmartHome()
            : new MqttLightSink(options.Host, options.Port, options.Topic, credentials.Read(options.CredentialName));
    }

    private static IFrameSource CreateFrameSource(IServiceProvider services, VideoSource source, CameraOptions camera)
    {
        TimeProvider time = services.GetRequiredService<TimeProvider>();
        return source switch
        {
            Webcam webcam => VideoCaptureFrameSource.ForWebcam(webcam.Index ?? camera.DeviceIndex, camera, time),
            NetworkCamera network => VideoCaptureFrameSource.ForStream(network.Address, time),
            RecordedMovements => new ReplayFrameSource(services.GetRequiredService<MovementRecording>(), time)
        };
    }

    // A replay needs neither a camera nor the models. A recording saves what the real recognition finds.
    private static void AddRecording(IServiceCollection services, CommandLineOptions startOptions)
    {
        if (startOptions.Source is RecordedMovements replay)
        {
            services.AddSingleton(_ => MovementRecording.Load(replay.Path));
            services.AddSingleton<IVisionPipeline>(sp => new ReplayVisionPipeline(sp.GetRequiredService<MovementRecording>()));
        }
        else if (startOptions.RecordPath is { } path)
        {
            services.AddSingleton(_ => MovementRecorder.Create(path));
            services.AddSingleton<IVisionPipeline>(sp => new RecordingVisionPipeline(
                sp.GetRequiredService<ParallelVisionPipeline>(), sp.GetRequiredService<MovementRecorder>(), sp.GetRequiredService<TimeProvider>()));
        }
        else
        {
            services.AddSingleton<IVisionPipeline>(sp => sp.GetRequiredService<ParallelVisionPipeline>());
        }
    }
}
