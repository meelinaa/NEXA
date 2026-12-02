using System;
using System.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NEXA.Application.Abstractions;
using NEXA.Application.Configuration;
using NEXA.Application.Gestures;
using NEXA.DependencyInjection;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Tracking.Hand;
using NEXA.Engine;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Tests.Fakes;

/// <summary>
/// Runs the real main loop with the same dependency injection setup as the app. Fakes replace the camera,
/// the recognition, the window, the keys, the Windows actions and the clock.
/// <para>
/// The camera only delivers the next frame after the previous one was shown. The results are therefore always
/// the same, even though the camera is read on another thread.
/// </para>
/// </summary>
public sealed class EngineHarness : IDisposable
{
    private readonly ServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="EngineHarness"/> class.
    /// </summary>
    /// <param name="useRealVision">Whether to use the real models instead of simulated hands.</param>
    /// <param name="configure">Replaces further services. It is called after all others are registered.</param>
    /// <param name="configuration">Optional settings. The default settings are used otherwise.</param>
    public EngineHarness(
        bool useRealVision = false,
        Action<ServiceCollection, EngineHarness>? configure = null,
        NexaConfiguration? configuration = null)
    {
        Vision = new FakeVisionPipeline(Time);
        Display.ImageShown = Source.AllowFrame;

        ServiceCollection services = new();
        services.AddNexaServices(configuration ?? new NexaConfiguration());
        services.AddSingleton<TimeProvider>(Time);
        services.AddSingleton<IFrameSource>(Source);
        services.AddSingleton<IDisplaySink>(Display);
        services.AddSingleton<IKeyboardEventSource>(Keyboard);
        services.AddSingleton<IGlobalHotkey>(Hotkey);
        services.AddSingleton<IStatusIndicator>(Indicator);
        services.AddSingleton<IDesktopOverlay>(Overlay);
        services.AddSingleton<IForegroundApp>(new FakeForegroundApp());
        services.AddSingleton<IBrightnessSink>(new FakeBrightnessSink());
        services.AddSingleton<ICalibrationStore>(new FakeCalibrationStore());
        services.AddSingleton<IPracticeStore>(new FakePracticeStore());
        services.AddSingleton<ICustomGestureStore>(new FakeCustomGestureStore());
        services.AddSingleton<IProgramLauncher>(new FakeProgramLauncher());
        services.AddSingleton<IInputSink>(Input);
        services.AddSingleton<IAudioSink, FakeAudioSink>();
        services.AddSingleton<IScreenshotSink, FakeScreenshotSink>();

        if (!useRealVision)
        {
            services.AddSingleton<IVisionPipeline>(Vision);
        }

        configure?.Invoke(services, this);

        _services = services.BuildServiceProvider();
        Engine = _services.GetRequiredService<NexaEngine>();
    }

    /// <summary>Gets the simulated clock.</summary>
    public FakeTimeProvider Time { get; } = new();

    /// <summary>Gets the fake camera.</summary>
    public FakeFrameSource Source { get; } = new();

    /// <summary>Gets the fake recognition.</summary>
    public FakeVisionPipeline Vision { get; }

    /// <summary>Gets the fake window.</summary>
    public FakeDisplaySink Display { get; } = new() { CaptureLastFrame = true };

    /// <summary>Gets the fake keys.</summary>
    public FakeKeyboardEventSource Keyboard { get; } = new();

    /// <summary>Gets the fake for the shortcut that works in all programs.</summary>
    public FakeGlobalHotkey Hotkey { get; } = new();

    /// <summary>Gets the fake for the mouse, the keyboard shortcuts and the windows.</summary>
    public FakeInputSink Input { get; } = new();

    /// <summary>Gets the fake icon next to the clock.</summary>
    public FakeStatusIndicator Indicator { get; } = new();

    /// <summary>Gets the remote control that the phone uses.</summary>
    public RemoteControl Remote => _services.GetRequiredService<RemoteControl>();

    /// <summary>Gets the fake for the feedback on the desktop.</summary>
    public FakeDesktopOverlay Overlay { get; } = new();

    /// <summary>Gets the real main loop.</summary>
    public NexaEngine Engine { get; }

    /// <summary>
    /// Gets a service of the real composition.
    /// </summary>
    /// <typeparam name="T">The type of the service.</typeparam>
    /// <returns>The service.</returns>
    public T Get<T>()
        where T : notnull
    {
        return _services.GetRequiredService<T>();
    }

    /// <summary>
    /// Runs the main loop until it ends or the test run is cancelled.
    /// </summary>
    /// <returns>The return value of <see cref="NexaEngine.Run"/>.</returns>
    public bool Run()
    {
        return RunUntil(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Runs the main loop until it ends or is cancelled. If it does not end within 30 seconds, the test fails instead
    /// of waiting forever.
    /// </summary>
    /// <param name="cancellationToken">Ends the main loop.</param>
    /// <returns>The return value of <see cref="NexaEngine.Run"/>.</returns>
    public bool RunUntil(CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
        using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);

        bool finishedNormally = Engine.Run(either.Token);

        Assert.False(timeout.IsCancellationRequested, "The main loop did not end.");
        return finishedNormally;
    }

    /// <summary>
    /// Shows the same hands for the given number of frames and then presses Q.
    /// </summary>
    /// <param name="frames">The number of frames.</param>
    /// <param name="hands">The visible hands.</param>
    /// <returns>The return value of <see cref="NexaEngine.Run"/>.</returns>
    public bool RunFrames(int frames, params TrackedHand[] hands)
    {
        Vision.GetHands = _ => hands;
        Keyboard.GetKey = () => Vision.ProcessedFrames >= frames ? 'q' : -1;
        return Run();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _services.Dispose();
        Display.Dispose();
        Source.Dispose();
    }
}
