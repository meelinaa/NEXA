using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NEXA.Application.Abstractions;
using NEXA.Application.Configuration;
using NEXA.Application.Gestures;
using NEXA.Application.Practice;
using NEXA.DependencyInjection;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Tracking.Face;
using NEXA.Domain.Tracking.Hand;
using NEXA.Engine;
using NEXA.Startup;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Fakes;

/// <summary>
/// Runs all gestures together, like the app does at 30 frames per second.
/// <para>
/// The gestures come from the same dependency injection setup as in the app. Only the adapters to Windows and
/// the clock are replaced, so several simulated seconds only take a fraction of a second.
/// </para>
/// </summary>
public sealed class GestureSimulator : IDisposable
{
    /// <summary>
    /// The simulated time between two frames.
    /// </summary>
    public static readonly TimeSpan FrameTime = TimeSpan.FromSeconds(1.0 / 30.0);

    private readonly LogEntries _log = LogEntries.Collect();
    private readonly ServiceProvider _services;
    private readonly GestureCoordinator _coordinator;
    private readonly IGestureArbitrator _arbitrator;
    private readonly Mat _frame = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));

    /// <summary>
    /// Initializes a new instance of the <see cref="GestureSimulator"/> class.
    /// </summary>
    /// <param name="showDemoObject">Whether to start with the virtual test object (<c>--demo</c>).</param>
    /// <param name="audio">Optional audio adapter with a prepared state.</param>
    /// <param name="useAllMonitors">Whether the pointer and held windows can use all monitors.</param>
    public GestureSimulator(bool showDemoObject = false, FakeAudioSink? audio = null, bool useAllMonitors = false)
    {
        Audio = audio ?? new FakeAudioSink();
        NexaConfiguration configuration = new();
        configuration.Gestures.UseAllMonitors = useAllMonitors;

        ServiceCollection services = new();
        services.AddNexaServices(configuration, CommandLineOptions.Parse(showDemoObject ? ["--demo"] : []));
        services.AddSingleton<TimeProvider>(Time);
        services.AddSingleton<IInputSink>(Practice);
        services.AddSingleton<IAudioSink>(Audio);
        services.AddSingleton<IScreenshotSink>(Screenshots);
        services.AddSingleton<IForegroundApp>(Foreground);
        services.AddSingleton<IBrightnessSink>(Brightness);
        services.AddSingleton<ICalibrationStore>(Calibration);
        services.AddSingleton<IPracticeStore>(PracticeStore);
        services.AddSingleton<ICustomGestureStore>(CustomGestures);
        services.AddSingleton<IProgramLauncher>(Launcher);
        services.AddSingleton<IDesktopOverlay>(new FakeDesktopOverlay());
        _services = services.BuildServiceProvider();

        Controllers = _services.GetRequiredService<NexaControllerBundle>();
        EmergencyStop = _services.GetRequiredService<EmergencyStop>();
        _arbitrator = _services.GetRequiredService<IGestureArbitrator>();
        _coordinator = _services.GetRequiredService<GestureCoordinator>();

        Input.LastFocusedWindow = null; // No window has been used yet, as after starting the app
    }

    /// <summary>Gets the simulated clock.</summary>
    public FakeTimeProvider Time { get; } = new();

    /// <summary>Gets the fake for the mouse, the keyboard and the windows.</summary>
    public FakeInputSink Input { get; } = new();

    /// <summary>Gets the output in front of <see cref="Input"/>, which holds back the actions during the practice.</summary>
    public PracticeInputSink Practice => field ??= new PracticeInputSink(Input);

    /// <summary>
    /// Returns a service of the app, for example a detector.
    /// </summary>
    /// <typeparam name="T">The type of the service.</typeparam>
    /// <returns>The service.</returns>
    public T Get<T>()
        where T : notnull => _services.GetRequiredService<T>();

    /// <summary>Gets the practice.</summary>
    public PracticeCoach Coach => _services.GetRequiredService<PracticeCoach>();

    /// <summary>Gets the fake for the speakers and the microphone.</summary>
    public FakeAudioSink Audio { get; }

    /// <summary>Gets the program in front. Without a name, no profile and no presentation is active.</summary>
    public FakeForegroundApp Foreground { get; } = new();

    /// <summary>Gets the fake for the brightness of the screens. The tests never change the real brightness.</summary>
    public FakeBrightnessSink Brightness { get; } = new();

    /// <summary>Gets the fake for the saved calibration. The tests never write into the folders of the user.</summary>
    public FakeCalibrationStore Calibration { get; } = new();

    /// <summary>Gets the fake for the results of the practice.</summary>
    public FakePracticeStore PracticeStore { get; } = new();

    /// <summary>Gets the fake for the own gestures. The tests never write into the folders of the user.</summary>
    public FakeCustomGestureStore CustomGestures { get; } = new();

    /// <summary>Gets the fake that starts programs.</summary>
    public FakeProgramLauncher Launcher { get; } = new();

    /// <summary>Gets the fake for screenshots.</summary>
    public FakeScreenshotSink Screenshots { get; } = new();

    /// <summary>Gets all gestures.</summary>
    public NexaControllerBundle Controllers { get; }

    /// <summary>Gets the emergency stop.</summary>
    public EmergencyStop EmergencyStop { get; }

    /// <summary>Gets or sets the visible face.</summary>
    public TrackedFace? Face { get; set; }

    /// <summary>Gets the name of the gesture that is in progress, or <c>null</c>.</summary>
    public string? ActiveGesture => _arbitrator.ActiveGesture;

    /// <summary>
    /// Shows the hands for one frame.
    /// </summary>
    /// <param name="hands">The visible hands. The first one is the primary hand.</param>
    public void ShowFrame(params TrackedHand[] hands)
    {
        Time.Advance(FrameTime);

        FrameContext context = new(_frame, [.. hands], Face);
        _coordinator.Process(context);
        _coordinator.Render(context);

        // After an error, the coordinator only resets the gesture. That must not go unnoticed in a test.
        Assert.Empty(_log.Errors);
    }

    /// <summary>
    /// Shows the hands for several frames.
    /// </summary>
    /// <param name="frames">The number of frames.</param>
    /// <param name="hands">The visible hands. The first one is the primary hand.</param>
    public void ShowFrames(int frames, params TrackedHand[] hands)
    {
        for (int i = 0; i < frames; i++)
        {
            ShowFrame(hands);
        }
    }

    /// <summary>
    /// Shows the hands for the given time.
    /// </summary>
    /// <param name="seconds">The simulated time in seconds.</param>
    /// <param name="hands">The visible hands. The first one is the primary hand.</param>
    public void ShowFor(double seconds, params TrackedHand[] hands)
    {
        ShowFrames((int)Math.Round(seconds / FrameTime.TotalSeconds), hands);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _services.Dispose();
        _frame.Dispose();
        _log.Dispose();
    }
}
