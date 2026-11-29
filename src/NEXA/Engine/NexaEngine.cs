using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using NEXA.Application.Configuration;
using NEXA.Application.Pipeline;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.Arbitration;
using NEXA.Domain.Tracking.Face;
using NEXA.Domain.Tracking.Hand;
using NEXA.Infrastructure.Adapters.Capture;
using NEXA.Infrastructure.Adapters.Display;
using NEXA.Infrastructure.Vision;
using NEXA.Infrastructure.Vision.Face;
using NEXA.Infrastructure.Vision.Hand;
using NEXA.Presentation.Overlays;
using OpenCvSharp;

namespace NEXA.Engine;

/// <summary>
/// Main application execution engine managing the real-time camera capture loop, multi-modal pipeline updates, and UI rendering passes.
/// <para>
/// <b>What it is:</b> The core application coordinator driving the real-time OpenCV AR loop via multi-threaded Producer-Consumer architecture.
/// </para>
/// </summary>
public class NexaEngine
{
    private readonly HandTracker _tracker;
    private readonly FaceTracker _faceTracker;
    private readonly IInputSink _inputSink;
    private readonly IAudioSink _audioSink;
    private readonly IScreenshotSink _screenshotSink;
    private readonly HandMeshRenderer _handRenderer;
    private readonly FaceMeshRenderer _faceRenderer;
    private readonly NexaControllerBundle _controllers;
    private readonly HudRenderer _hudRenderer;
    private readonly KeyboardCommandHandler _commandHandler;
    private readonly IFrameSource _frameSource;
    private readonly IDisplaySink _displaySink;
    private readonly IKeyboardEventSource _keyboardSource;
    private readonly IVisionPipeline _visionPipeline;
    private readonly IGestureArbitrator _gestureArbitrator;
    private readonly CameraOptions _cameraOptions;

    /// <summary>
    /// Initializes a new instance of the <see cref="NexaEngine"/> class.
    /// </summary>
    /// <param name="tracker">Hand tracking pipeline (palm detection + landmark estimation).</param>
    /// <param name="faceTracker">Face detection and landmark pipeline.</param>
    /// <param name="inputSink">Win32 mouse/keyboard/window interop adapter.</param>
    /// <param name="audioSink">CoreAudio volume and mute adapter.</param>
    /// <param name="screenshotSink">GDI screen capture adapter.</param>
    /// <param name="handRenderer">Hand skeleton AR overlay renderer.</param>
    /// <param name="faceRenderer">Face mesh AR overlay renderer.</param>
    /// <param name="controllers">Aggregate bundle of all gesture-domain controllers.</param>
    /// <param name="hudRenderer">Telemetry HUD overlay renderer.</param>
    /// <param name="commandHandler">Keyboard hotkey dispatcher.</param>
    /// <param name="frameSource">Optional camera frame source (defaults to OpenCV webcam).</param>
    /// <param name="displaySink">Optional display output (defaults to OpenCV window).</param>
    /// <param name="keyboardSource">Optional keyboard event source (defaults to OpenCV WaitKey).</param>
    /// <param name="visionPipeline">Optional asynchronous multi-model vision pipeline.</param>
    /// <param name="gestureArbitrator">Optional gesture arbitrator enforcing mutual exclusion.</param>
    /// <param name="cameraOptions">Optional camera resolution and frame rate.</param>
    public NexaEngine(
        HandTracker tracker,
        FaceTracker faceTracker,
        IInputSink inputSink,
        IAudioSink audioSink,
        IScreenshotSink screenshotSink,
        HandMeshRenderer handRenderer,
        FaceMeshRenderer faceRenderer,
        NexaControllerBundle controllers,
        HudRenderer hudRenderer,
        KeyboardCommandHandler commandHandler,
        IFrameSource? frameSource = null,
        IDisplaySink? displaySink = null,
        IKeyboardEventSource? keyboardSource = null,
        IVisionPipeline? visionPipeline = null,
        IGestureArbitrator? gestureArbitrator = null,
        CameraOptions? cameraOptions = null)
    {
        _tracker = tracker;
        _faceTracker = faceTracker;
        _inputSink = inputSink;
        _audioSink = audioSink;
        _screenshotSink = screenshotSink;
        _handRenderer = handRenderer;
        _faceRenderer = faceRenderer;
        _controllers = controllers;
        _hudRenderer = hudRenderer;
        _commandHandler = commandHandler;
        _frameSource = frameSource ?? new OpenCvFrameSource();
        _displaySink = displaySink ?? new OpenCvDisplaySink();
        _keyboardSource = keyboardSource ?? new OpenCvKeyboardEventSource();
        _visionPipeline = visionPipeline ?? new AsyncVisionPipeline(tracker, faceTracker);
        _gestureArbitrator = gestureArbitrator ?? new GestureArbitrator();
        _cameraOptions = cameraOptions ?? new CameraOptions();
    }

    /// <summary>
    /// Opens the camera stream and runs the interactive frame processing loop synchronously.
    /// </summary>
    /// <param name="webcamIndex">Index of the camera device.</param>
    /// <returns><c>true</c> after a normal exit, or <c>false</c> if the video source could not be opened.</returns>
    public bool Run(int webcamIndex = 0)
    {
        Console.WriteLine($"Opening Camera (Index {webcamIndex})...");

        if (!_frameSource.Open(webcamIndex))
        {
            PrintVideoSourceError(webcamIndex);
            return false;
        }

        ConfigureCamera();

        // Run every model once, so that the first real frame is not slowed down
        _visionPipeline.WarmUpAsync().GetAwaiter().GetResult();

        using Mat frame = new();

        _commandHandler.PrintControls();

        int frameCount = 0;
        double currentFps = 0.0;
        Stopwatch fpsStopwatch = Stopwatch.StartNew();
        bool showHud = true;

        while (true)
        {
            if (!_frameSource.Read(frame) || frame.Empty())
            {
                int idleKey = _keyboardSource.WaitKey(10);
                if (idleKey != -1)
                {
                    bool continueRunning = _commandHandler.ProcessKey(
                        idleKey,
                        _cameraOptions.FrameWidth,
                        _cameraOptions.FrameHeight,
                        _tracker,
                        _handRenderer,
                        _faceRenderer,
                        _controllers,
                        ref showHud);

                    if (!continueRunning)
                    {
                        break;
                    }
                }
                continue;
            }

            // Mirror camera frame horizontally for natural selfie-view AR interaction
            Cv2.Flip(frame, frame, FlipMode.Y);

            // 1. Vision Inference (Hands & Face)
            List<TrackedHand> trackedHands = _tracker.ProcessFrame(frame);
            TrackedFace? primaryFace = _faceTracker.ProcessFrame(frame);
            FrameContext context = new(frame, trackedHands, primaryFace, _gestureArbitrator);

            // 2. Domain Processors Update Pass (Decoupled via IFrameProcessor)
            foreach (IFrameProcessor processor in _controllers.Processors)
            {
                processor.Process(context);
            }

            // 3. Visual Render Passes
            _faceRenderer.Render(frame, primaryFace);
            _handRenderer.Render(frame, trackedHands);

            foreach (IFrameProcessor processor in _controllers.Processors)
            {
                processor.Render(context);
            }

            // 4. Performance & Telemetry HUD
            frameCount++;
            if (fpsStopwatch.ElapsedMilliseconds >= 500)
            {
                currentFps = frameCount * 1000.0 / fpsStopwatch.ElapsedMilliseconds;
                frameCount = 0;
                fpsStopwatch.Restart();
            }

            if (showHud)
            {
                _hudRenderer.Render(frame, currentFps, trackedHands.Count, _tracker.SmoothingEnabled, _controllers);
            }

            _displaySink.ShowImage(frame);

            // 5. Keyboard Handling
            int key = _keyboardSource.WaitKey(1);
            if (key != -1)
            {
                bool continueRunning = _commandHandler.ProcessKey(
                    key,
                    frame.Width,
                    frame.Height,
                    _tracker,
                    _handRenderer,
                    _faceRenderer,
                    _controllers,
                    ref showHud);

                if (!continueRunning)
                {
                    break;
                }
            }
        }

        Console.WriteLine("Shutting down NEXA Hand Tracking...");
        return true;
    }

    /// <summary>
    /// Executes the multi-threaded asynchronous Producer-Consumer engine loop decoupling camera ingestion from ONNX vision inference via <see cref="Channel{T}"/> and zero-allocation <see cref="MatRingBuffer"/>.
    /// </summary>
    /// <param name="webcamIndex">Index of the camera device.</param>
    /// <param name="cancellationToken">Cancellation token for graceful termination.</param>
    public async Task RunAsync(int webcamIndex = 0, CancellationToken cancellationToken = default)
    {
        Console.WriteLine($"Opening Camera Async (Index {webcamIndex})...");

        if (!_frameSource.Open(webcamIndex))
        {
            PrintVideoSourceError(webcamIndex);
            return;
        }

        ConfigureCamera();

        _commandHandler.PrintControls();

        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        // Run every model once, so that the first real frame is not slowed down
        await _visionPipeline.WarmUpAsync(cts.Token).ConfigureAwait(false);

        // Zero-allocation reusable native Mat ring buffer
        using MatRingBuffer ringBuffer = new(capacity: 4);

        // Bounded Channel with Capacity 1 and DropOldest guarantees Zero-Latency:
        // The capture thread constantly pushes fresh frames, discarding stale unconsumed ones.
        Channel<Mat> frameChannel = Channel.CreateBounded<Mat>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = true
        });

        // 1. Producer Task: Camera Capture Thread running at max frame rate (e.g. 60 fps)
        Task producerTask = Task.Run(() =>
        {
            try
            {
                while (!cts.Token.IsCancellationRequested)
                {
                    Mat rawFrame = ringBuffer.Rent();
                    if (!_frameSource.Read(rawFrame) || rawFrame.Empty())
                    {
                        ringBuffer.Return(rawFrame);
                        Thread.Sleep(5);
                        continue;
                    }

                    // Horizontal flip for mirror view in-place
                    Cv2.Flip(rawFrame, rawFrame, FlipMode.Y);

                    if (!frameChannel.Writer.TryWrite(rawFrame))
                    {
                        // Channel dropped unconsumed/full item; recycle frame back to pool
                        ringBuffer.Return(rawFrame);
                    }
                }
            }
            catch (OperationCanceledException) { }
            finally
            {
                frameChannel.Writer.Complete();
            }
        }, cts.Token);

        // 2. Consumer Task: AI Inferenz & UI Rendering Pipeline
        int frameCount = 0;
        double currentFps = 0.0;
        Stopwatch fpsStopwatch = Stopwatch.StartNew();
        bool showHud = true;

        try
        {
            ChannelReader<Mat> reader = frameChannel.Reader;

            while (await reader.WaitToReadAsync(cts.Token).ConfigureAwait(false))
            {
                while (reader.TryRead(out Mat? frame))
                {
                    if (frame == null || frame.Empty())
                    {
                        ringBuffer.Return(frame);
                        continue;
                    }

                    try
                    {
                        // 1. Parallel Asynchronous Vision Inference (Hands + Face)
                        (List<TrackedHand> trackedHands, TrackedFace? primaryFace) =
                            await _visionPipeline.ProcessAsync(frame, cts.Token).ConfigureAwait(false);

                        FrameContext context = new(frame, trackedHands, primaryFace, _gestureArbitrator);

                        // 2. Domain Processors Update Pass
                        foreach (IFrameProcessor processor in _controllers.Processors)
                        {
                            processor.Process(context);
                        }

                        // 3. Visual Render Passes
                        _faceRenderer.Render(frame, primaryFace);
                        _handRenderer.Render(frame, trackedHands);

                        foreach (IFrameProcessor processor in _controllers.Processors)
                        {
                            processor.Render(context);
                        }

                        // 4. Performance & Telemetry HUD
                        frameCount++;
                        if (fpsStopwatch.ElapsedMilliseconds >= 500)
                        {
                            currentFps = frameCount * 1000.0 / fpsStopwatch.ElapsedMilliseconds;
                            frameCount = 0;
                            fpsStopwatch.Restart();
                        }

                        if (showHud)
                        {
                            _hudRenderer.Render(frame, currentFps, trackedHands.Count, _tracker.SmoothingEnabled, _controllers);
                        }

                        _displaySink.ShowImage(frame);

                        // 5. Keyboard Handling
                        int key = _keyboardSource.WaitKey(1);
                        if (key != -1)
                        {
                            bool continueRunning = _commandHandler.ProcessKey(
                                key,
                                frame.Width,
                                frame.Height,
                                _tracker,
                                _handRenderer,
                                _faceRenderer,
                                _controllers,
                                ref showHud);

                            if (!continueRunning)
                            {
                                cts.Cancel();
                                break;
                            }
                        }
                    }
                    finally
                    {
                        // Return processed frame back to ring buffer for zero-alloc recycling
                        ringBuffer.Return(frame);
                    }
                }
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            cts.Cancel();

            // Recycle any remaining frames in channel
            while (frameChannel.Reader.TryRead(out Mat? leftover))
            {
                ringBuffer.Return(leftover);
            }

            await producerTask.ConfigureAwait(false);
        }

        Console.WriteLine("Shutting down NEXA Hand Tracking (Async)...");
    }

    /// <summary>
    /// Runs every model once, so that the first real frame is not slowed down.
    /// </summary>
    /// <param name="cancellationToken">Optional cancellation token.</param>
    public Task WarmUpAsync(CancellationToken cancellationToken = default)
    {
        return _visionPipeline.WarmUpAsync(cancellationToken);
    }

    private void ConfigureCamera()
    {
        _frameSource.Set(VideoCaptureProperties.FrameWidth, _cameraOptions.FrameWidth);
        _frameSource.Set(VideoCaptureProperties.FrameHeight, _cameraOptions.FrameHeight);
        _frameSource.Set(VideoCaptureProperties.Fps, _cameraOptions.TargetFps);
    }

    private static void PrintVideoSourceError(int webcamIndex)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"[ERROR] Could not open the video source (webcam index {webcamIndex}).");
        Console.WriteLine("[ERROR] Check the connection or choose another webcam with --cam <index>.");
        Console.ResetColor();
    }
}
