using System;
using System.Threading;
using NEXA.Application.Abstractions;
using NEXA.Application.Gestures;
using NEXA.Application.Pipeline;
using NEXA.Domain.Gestures.Wake;
using NEXA.Domain.Timing;
using NEXA.Presentation.Overlays;
using NEXA.Startup;
using OpenCvSharp;
using Serilog;

namespace NEXA.Engine;

/// <summary>
/// The main loop of the app. It takes the newest frame, recognizes the hands and the face, runs the gestures and
/// shows the result.
/// <para>
/// The loop runs on a single thread, because the window and its keys must always be used from the same thread.
/// Only reading the camera and the recognition also use other threads.
/// </para>
/// </summary>
public sealed class NexaEngine
{
    /// <summary>
    /// If no frame arrives for this long, the waiting screen is shown.
    /// </summary>
    public static readonly TimeSpan SignalTimeout = TimeSpan.FromMilliseconds(500);

    private static readonly TimeSpan FrameTimeout = TimeSpan.FromMilliseconds(10);
    private static readonly ILogger Logger = Log.ForContext<NexaEngine>();

    private readonly IFrameSource _frameSource;
    private readonly IVisionPipeline _vision;
    private readonly GestureCoordinator _gestures;
    private readonly OverlayRenderer _overlays;
    private readonly IDisplaySink _display;
    private readonly IKeyboardEventSource _keyboard;
    private readonly KeyboardCommandHandler _commandHandler;
    private readonly IGlobalHotkey _hotkey;
    private readonly EmergencyStop _emergencyStop;
    private readonly IStatusIndicator _indicator;
    private readonly WakeDetector? _wake;
    private readonly RemoteControl? _remote;
    private readonly LiveSettings? _liveSettings;
    private readonly GestureTimer _sinceLastFrame;
    private bool _hasLoggedVisionError;

    /// <summary>
    /// Initializes a new instance of the <see cref="NexaEngine"/> class.
    /// </summary>
    /// <param name="frameSource">Delivers the camera frames.</param>
    /// <param name="vision">Recognizes the hands and the face.</param>
    /// <param name="gestures">Runs the gestures.</param>
    /// <param name="overlays">Draws onto the frames.</param>
    /// <param name="display">Shows the images.</param>
    /// <param name="keyboard">Reads the keys that are pressed in the window.</param>
    /// <param name="commandHandler">Handles these keys.</param>
    /// <param name="hotkey">Activates the emergency stop from every program.</param>
    /// <param name="emergencyStop">Stops all gestures.</param>
    /// <param name="time">The source of the time.</param>
    public NexaEngine(
        IFrameSource frameSource,
        IVisionPipeline vision,
        GestureCoordinator gestures,
        OverlayRenderer overlays,
        IDisplaySink display,
        IKeyboardEventSource keyboard,
        KeyboardCommandHandler commandHandler,
        IGlobalHotkey hotkey,
        EmergencyStop emergencyStop,
        IStatusIndicator indicator,
        TimeProvider time,
        WakeDetector? wake = null,
        RemoteControl? remote = null,
        LiveSettings? liveSettings = null)
    {
        _frameSource = frameSource;
        _vision = vision;
        _gestures = gestures;
        _overlays = overlays;
        _display = display;
        _keyboard = keyboard;
        _commandHandler = commandHandler;
        _hotkey = hotkey;
        _emergencyStop = emergencyStop;
        _indicator = indicator;
        _wake = wake;
        _remote = remote;
        _liveSettings = liveSettings;
        _sinceLastFrame = new GestureTimer(time);
    }

    /// <summary>
    /// Opens the video source and runs the main loop until the user exits.
    /// </summary>
    /// <param name="cancellationToken">Ends the main loop.</param>
    /// <returns><c>true</c> after a normal exit, or <c>false</c> if the video source could not be opened.</returns>
    public bool Run(CancellationToken cancellationToken = default)
    {
        Console.WriteLine($"Opening the {_frameSource.Name}...");

        if (!_frameSource.Open())
        {
            PrintVideoSourceError();
            return false;
        }

        if (_frameSource.ConnectInfo is { } connectInfo)
        {
            // Only on the console, because the address contains the access code and the log is saved
            Console.WriteLine($"Scan the QR code in the NEXA window, or open this address: {connectInfo.Url}");
        }

        _vision.WarmUp();
        _commandHandler.PrintControls(Console.Out);

        using (RegisterEmergencyStop())
        using (FrameGrabber grabber = new(_frameSource))
        {
            ProcessFrames(grabber, cancellationToken);
        }

        Console.WriteLine("NEXA has been closed.");
        return true;
    }

    private void ProcessFrames(FrameGrabber grabber, CancellationToken cancellationToken)
    {
        Mat frame = new();
        bool isWaiting = false;

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                if (grabber.TryGetNewest(ref frame, FrameTimeout))
                {
                    _sinceLastFrame.Restart();
                    isWaiting = false;
                    ProcessFrame(frame);
                }
                else if (!isWaiting && !_sinceLastFrame.IsWithin(SignalTimeout))
                {
                    // Without images, nobody sees what the gestures do. A pressed mouse button is released.
                    _gestures.StopAll();

                    // The window keeps showing this image until new frames arrive
                    isWaiting = true;
                    using Mat waitingScreen = WaitingScreenRenderer.Create(_frameSource.Name, _frameSource.ConnectInfo);
                    _display.ShowImage(waitingScreen);
                }

                int key = _keyboard.PollKey();
                if (key != -1 && !_commandHandler.ProcessKey(key, frame.Width, frame.Height))
                {
                    return;
                }

                // Without this check, the next frame would open the window again
                if (_display.IsClosed || !ProcessStatus())
                {
                    return;
                }
            }
        }
        finally
        {
            // A mouse button that is still pressed would stay pressed after NEXA has ended
            _gestures.StopAll();
            frame.Dispose();
        }
    }

    // Returns false if NEXA should end
    private bool ProcessStatus()
    {
        NexaStatus status = _emergencyStop.IsActive ? NexaStatus.Stopped : _wake is { IsAwake: false } ? NexaStatus.Asleep : NexaStatus.Active;
        _indicator.Show(status);
        _remote?.Report(status);

        // Changed settings are only taken over between gestures
        _liveSettings?.Update();

        switch (_indicator.ReadCommand())
        {
            case StatusCommand.ToggleStop when _emergencyStop.IsActive:
                _emergencyStop.Reset();
                break;
            case StatusCommand.ToggleStop:
                _emergencyStop.Activate();
                break;
            case StatusCommand.Exit:
                return false;
        }

        return true;
    }

    private void ProcessFrame(Mat frame)
    {
        Cv2.Flip(frame, frame, FlipMode.Y); // Show the image like a mirror

        VisionResult result = Recognize(frame);
        FrameContext context = new(frame, result.Hands, result.Face);

        _gestures.Process(context);
        _overlays.Render(context);
        _display.ShowImage(frame);
    }

    private VisionResult Recognize(Mat frame)
    {
        try
        {
            VisionResult result = _vision.Process(frame);
            _hasLoggedVisionError = false;
            return result;
        }
        catch (Exception ex)
        {
            // Repeated errors are only logged once
            if (!_hasLoggedVisionError)
            {
                _hasLoggedVisionError = true;
                Logger.Error(ex, "The hands and the face could not be recognized");
            }

            return new VisionResult([], null); // Without hands, the gestures end
        }
    }

    private IDisposable? RegisterEmergencyStop()
    {
        IDisposable? registration = _hotkey.TryRegister(_emergencyStop.Activate);

        if (registration != null)
        {
            Console.WriteLine($"Emergency stop: {_hotkey.Keys} stops all gestures in every program.");
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine($"[WARNING] Another program uses {_hotkey.Keys}. The emergency stop only works with P in the NEXA window.");
            Console.ResetColor();
        }

        return registration;
    }

    private void PrintVideoSourceError()
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"[ERROR] Could not open the {_frameSource.Name}.");
        Console.WriteLine("[ERROR] Check the connection, or choose another source with --cam <index> or --url <address>.");
        Console.ResetColor();
    }
}
