using System;
using System.Threading;
using NEXA.Application.Gestures;
using NEXA.Application.Pipeline;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Timing;
using NEXA.Presentation.Overlays;
using OpenCvSharp;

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

    private readonly IFrameSource _frameSource;
    private readonly IVisionPipeline _vision;
    private readonly GestureCoordinator _gestures;
    private readonly NexaControllerBundle _controllers;
    private readonly HandMeshRenderer _handRenderer;
    private readonly FaceMeshRenderer _faceRenderer;
    private readonly HudRenderer _hudRenderer;
    private readonly WaitingScreenRenderer _waitingScreen;
    private readonly KeyboardCommandHandler _commandHandler;
    private readonly IDisplaySink _display;
    private readonly IKeyboardEventSource _keyboard;
    private readonly GestureTimer _sinceLastFrame;
    private readonly FrameRateCounter _frameRate;

    /// <summary>
    /// Initializes a new instance of the <see cref="NexaEngine"/> class.
    /// </summary>
    /// <param name="frameSource">Delivers the camera frames.</param>
    /// <param name="vision">Recognizes the hands and the face.</param>
    /// <param name="gestures">Runs the gestures.</param>
    /// <param name="controllers">All gestures, for their status lines in the HUD.</param>
    /// <param name="handRenderer">Draws the hands.</param>
    /// <param name="faceRenderer">Draws the face.</param>
    /// <param name="hudRenderer">Draws the HUD.</param>
    /// <param name="waitingScreen">Draws the image that is shown while there are no frames.</param>
    /// <param name="commandHandler">Handles the keys.</param>
    /// <param name="display">Shows the images.</param>
    /// <param name="keyboard">Reads the keys.</param>
    /// <param name="time">The source of the time.</param>
    public NexaEngine(
        IFrameSource frameSource,
        IVisionPipeline vision,
        GestureCoordinator gestures,
        NexaControllerBundle controllers,
        HandMeshRenderer handRenderer,
        FaceMeshRenderer faceRenderer,
        HudRenderer hudRenderer,
        WaitingScreenRenderer waitingScreen,
        KeyboardCommandHandler commandHandler,
        IDisplaySink display,
        IKeyboardEventSource keyboard,
        TimeProvider time)
    {
        _frameSource = frameSource;
        _vision = vision;
        _gestures = gestures;
        _controllers = controllers;
        _handRenderer = handRenderer;
        _faceRenderer = faceRenderer;
        _hudRenderer = hudRenderer;
        _waitingScreen = waitingScreen;
        _commandHandler = commandHandler;
        _display = display;
        _keyboard = keyboard;
        _sinceLastFrame = new GestureTimer(time);
        _frameRate = new FrameRateCounter(time);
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

        if (_frameSource.ConnectUrl != null)
        {
            // Only on the console, because the address contains the access code and the log is saved
            Console.WriteLine($"Scan the QR code in the NEXA window, or open this address: {_frameSource.ConnectUrl}");
        }

        _vision.WarmUp();
        _commandHandler.PrintControls();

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
                    // The window keeps showing this image until new frames arrive
                    isWaiting = true;
                    using Mat waitingScreen = _waitingScreen.Create(_frameSource.Name, _frameSource.ConnectUrl);
                    _display.ShowImage(waitingScreen);
                }

                int key = _keyboard.PollKey();
                if (key != -1 && !_commandHandler.ProcessKey(key, frame.Width, frame.Height))
                {
                    return;
                }

                // Without this check, the next frame would open the window again
                if (_display.IsClosed)
                {
                    return;
                }
            }
        }
        finally
        {
            frame.Dispose();
        }
    }

    private void ProcessFrame(Mat frame)
    {
        Cv2.Flip(frame, frame, FlipMode.Y); // Show the image like a mirror

        VisionResult result = _vision.Process(frame);
        FrameContext context = new(frame, result.Hands, result.Face);

        _gestures.Process(context);

        _faceRenderer.Render(frame, result.Face);
        _handRenderer.Render(frame, result.Hands);
        _gestures.Render(context);
        _hudRenderer.Render(frame, _frameRate.Update(), result.Hands.Count, _vision.SmoothingEnabled, _controllers);

        _display.ShowImage(frame);
    }

    private void PrintVideoSourceError()
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"[ERROR] Could not open the {_frameSource.Name}.");
        Console.WriteLine("[ERROR] Check the connection, or choose another source with --cam <index> or --url <address>.");
        Console.ResetColor();
    }
}
