using Microsoft.Extensions.DependencyInjection;
using NEXA.Application.Abstractions;
using NEXA.Application.Configuration;
using NEXA.Application.Gestures;
using NEXA.Application.Practice;
using NEXA.Application.Profiles;
using NEXA.DependencyInjection;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.Wake;
using NEXA.Domain.Profiles;
using NEXA.Engine;
using NEXA.Infrastructure.Adapters.Capture;
using NEXA.Infrastructure.Adapters.Display;
using NEXA.Infrastructure.Adapters.Input;
using NEXA.Infrastructure.Adapters.Output;
using NEXA.Infrastructure.Recording;
using NEXA.Infrastructure.Vision;
using NEXA.Infrastructure.Vision.Face;
using NEXA.Presentation.Gestures.AwayLock;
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
using NEXA.TestSupport;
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
        Assert.Equal("webcam 0", provider.GetRequiredService<IFrameSource>().Name);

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

    // Nothing is opened here. Opening the source is the job of the main loop.
    [Theory]
    [InlineData("webcam 3")]
    [InlineData("webcam 1", "--cam", "1")]
    [InlineData("stream http://camera.local", "--url", "http://camera.local/video")]
    [InlineData("phone camera", "--phone")]
    public void StartOptions_SelectTheVideoSource(string expectedName, params string[] args)
    {
        NexaConfiguration configuration = new();
        configuration.Camera.DeviceIndex = 3;

        using ServiceProvider provider = BuildProviderWithFakes(configuration, args);

        Assert.Equal(expectedName, provider.GetRequiredService<IFrameSource>().Name);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheWakeGesture_IsOnlyUsedIfItIsSwitchedOn(bool isOn)
    {
        NexaConfiguration configuration = new();
        configuration.Gestures.RequireWakeGesture = isOn;
        configuration.Gestures.WakeHoldSeconds = 2.5;
        configuration.Gestures.SleepAfterSeconds = 45;

        using ServiceProvider provider = BuildProviderWithFakes(configuration);
        WakeDetector? wake = provider.GetService<WakeDetector>();

        Assert.Equal(isOn, wake != null);
        if (wake != null)
        {
            Assert.Equal((TimeSpan.FromSeconds(2.5), TimeSpan.FromSeconds(45)), (wake.HoldDuration, wake.SleepAfter));
        }

        Assert.IsType<Win32TrayIcon>(provider.GetRequiredService<IStatusIndicator>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheAwayLock_UsesTheSettings(bool isOn)
    {
        NexaConfiguration configuration = new();
        configuration.Gestures.LockWhenAway = isOn;
        configuration.Gestures.AwaySeconds = 120;
        configuration.Gestures.LockCountdownSeconds = 15;

        using ServiceProvider provider = BuildProviderWithFakes(configuration);
        AwayLockController awayLock = provider.GetServices<ISwitchableGesture>().OfType<AwayLockController>().Single();

        Assert.Equal(isOn, awayLock.Enabled);
        Assert.Equal((TimeSpan.FromSeconds(120), TimeSpan.FromSeconds(15)), (awayLock.Detector.AwayTime, awayLock.Detector.Countdown));
        Assert.IsType<Win32UserActivity>(provider.GetRequiredService<IUserActivity>());
    }

    [Fact]
    public void WithProfiles_TheKeysOfTheProgramInFrontAreSent()
    {
        NexaConfiguration configuration = new();
        configuration.Profiles.Add(new ProfileOptions { App = "POWERPNT", Keys = { ["DesktopSwitch.Right"] = "Right" } });

        using ServiceProvider provider = new ServiceCollection().AddNexaServices(configuration).BuildServiceProvider();

        Assert.IsType<ProfileInputSink>(Assert.IsType<PracticeInputSink>(provider.GetRequiredService<IInputSink>()).Inner);
        Assert.Equal(["POWERPNT"], provider.GetRequiredService<ProfileSelector>().Apps);
        Assert.IsType<Win32ForegroundApp>(provider.GetRequiredService<IForegroundApp>());
    }

    // The prediction is only used if it is switched on. Then the pointer is ahead of a moving hand.
    [Theory]
    [InlineData(0, false)]
    [InlineData(40, true)]
    public void ThePrediction_ComesFromTheSettings(int milliseconds, bool predicts)
    {
        NexaConfiguration configuration = new();
        configuration.Filtering.PredictionMilliseconds = milliseconds;

        Assert.Equal(predicts, MovePointer(configuration) > MovePointer(new NexaConfiguration()));
    }

    private static int MovePointer(NexaConfiguration configuration)
    {
        Microsoft.Extensions.Time.Testing.FakeTimeProvider time = new();
        FakeInputSink input = new();
        ServiceCollection services = new();
        services.AddNexaServices(configuration);
        services.AddSingleton<TimeProvider>(time);
        services.AddSingleton<IInputSink>(input);
        using ServiceProvider provider = services.BuildServiceProvider();
        NEXA.Presentation.Gestures.Mouse.MouseController mouse = provider.GetRequiredService<NexaControllerBundle>().Mouse;

        for (int i = 0; i < 10; i++)
        {
            time.Advance(TimeSpan.FromMilliseconds(33));
            mouse.Update(HandPoses.Create(HandPose.Pointing, 400 + 30 * i), 1280, 720);
        }

        return input.CursorX;
    }

    [Fact]
    public void TheProfiles_ComeFromTheSettings()
    {
        NexaConfiguration configuration = new();
        configuration.Profiles.Add(new ProfileOptions { App = "chrome.exe", Off = ["Scroll"], Keys = { ["TrackSkip.Next"] = "Alt+Right" } });

        AppProfile profile = Assert.Single(ServiceCollectionExtensions.CreateProfiles(configuration));

        Assert.Equal("chrome", profile.App);
        Assert.Contains("Scroll", (IReadOnlySet<string>)profile.Off);
        Assert.True(profile.TryGetKeys("TrackSkip.Next", out KeyCombination keys));
        Assert.Equal(KeyCombination.Parse("Alt+Right"), keys);
    }

    [Fact]
    public void WithoutProfiles_TheInputGoesDirectlyToWindows()
    {
        using ServiceProvider provider = new ServiceCollection().AddNexaServices(new NexaConfiguration()).BuildServiceProvider();

        Assert.IsType<Win32InputSink>(Assert.IsType<PracticeInputSink>(provider.GetRequiredService<IInputSink>()).Inner);
    }

    // A misspelled gesture would otherwise silently switch nothing off
    [Fact]
    public void AProfileThatSwitchesOffAnUnknownGesture_IsRejectedAtTheStart()
    {
        NexaConfiguration configuration = new();
        configuration.Profiles.Add(new ProfileOptions { App = "POWERPNT", Off = ["Scrol"] });

        using ServiceProvider provider = BuildProviderWithFakes(configuration);
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<GestureCoordinator>());

        Assert.Contains("'Scrol'", error.Message);
        Assert.Contains("Scroll", error.Message);
    }

    // A replay needs neither a camera nor the models
    [Fact]
    public void AReplay_ReplacesTheCameraAndTheRecognition()
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("nexa-di-");
        try
        {
            string path = Path.Combine(folder.FullName, "movements.jsonl.zst");
            using (MovementRecorder recorder = MovementRecorder.Create(path))
            {
                recorder.Write(TimeSpan.Zero, 640, 480, new VisionResult([], null));
            }

            using ServiceProvider provider = BuildProviderWithFakes(args: ["--replay", path]);

            Assert.IsType<ReplayVisionPipeline>(provider.GetRequiredService<IVisionPipeline>());
            Assert.Equal("Recording movements.jsonl.zst", provider.GetRequiredService<IFrameSource>().Name);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void ARecording_SavesWhatTheRealRecognitionFinds()
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("nexa-di-");
        try
        {
            string path = Path.Combine(folder.FullName, "new.jsonl.zst");

            using (ServiceProvider provider = BuildProviderWithFakes(args: ["--record", path]))
            {
                Assert.IsType<RecordingVisionPipeline>(provider.GetRequiredService<IVisionPipeline>());
                Assert.True(File.Exists(path));
            }

            using ServiceProvider normal = BuildProviderWithFakes();
            Assert.IsType<ParallelVisionPipeline>(normal.GetRequiredService<IVisionPipeline>());
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void WithDemoOption_TheTestObjectIsShown()
    {
        using ServiceProvider provider = BuildProviderWithFakes(args: "--demo");

        Assert.NotNull(provider.GetRequiredService<NexaControllerBundle>().VirtualObject);
    }

    // With a shared detector, changing the size of the test object also affected the window.
    [Fact]
    public void WindowAndTestObject_HaveSeparateResizeDetectors()
    {
        using ServiceProvider provider = BuildProviderWithFakes(args: "--demo");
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
        Assert.Equal(320f, bundle.WindowGrab.Detector.MapFromScreen(0, 0, 1280, 720).camX, 3);
        Assert.True(bundle.Mouse.Detector.MapToScreen(330, 360, 1280, 720).screenX > 0);
    }

    // The fakes replace the adapters that would access the sound devices, the mouse and the screen.
    private static ServiceProvider BuildProviderWithFakes(NexaConfiguration? configuration = null, params string[] args)
    {
        ServiceCollection services = new();
        services.AddNexaServices(configuration ?? new NexaConfiguration(), CommandLineOptions.Parse(args));
        services.AddSingleton<IInputSink, FakeInputSink>();
        services.AddSingleton<IAudioSink, FakeAudioSink>();
        services.AddSingleton<IScreenshotSink, FakeScreenshotSink>();

        return services.BuildServiceProvider();
    }
}
