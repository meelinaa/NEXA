using System;
using System.IO;
using System.Threading;
using NEXA.Application.Abstractions;
using NEXA.Application.Configuration;
using NEXA.Domain.Timing;
using OpenCvSharp;
using Serilog;

namespace NEXA.Infrastructure.Adapters.Capture;

/// <summary>
/// Reads frames from a webcam or a network stream with OpenCV. If the connection is lost, the source is opened again.
/// </summary>
public sealed class VideoCaptureFrameSource : IFrameSource
{
    /// <summary>
    /// If no frame arrives for this long, the source is opened again.
    /// </summary>
    public static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(3);

    private static readonly TimeSpan DisposeTimeout = TimeSpan.FromSeconds(1);
    private static readonly ILogger Logger = Log.ForContext<VideoCaptureFrameSource>();

    // Without these limits, OpenCV waits up to 30 seconds for a stream that does not respond.
    private static readonly int[] StreamTimeouts =
    [
        53, 5000, // CAP_PROP_OPEN_TIMEOUT_MSEC
        54, 2000  // CAP_PROP_READ_TIMEOUT_MSEC
    ];

    private readonly Func<VideoCapture> _createCapture;
    private readonly GestureTimer _sinceLastFrame;
    private readonly Lock _lock = new();
    private VideoCapture? _capture;

    /// <summary>
    /// Initializes a new instance of the <see cref="VideoCaptureFrameSource"/> class.
    /// </summary>
    /// <param name="name">The name that is shown to the user.</param>
    /// <param name="createCapture">Opens the webcam or the stream. It is called again when the connection is lost.</param>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    internal VideoCaptureFrameSource(string name, Func<VideoCapture> createCapture, TimeProvider? time)
    {
        Name = name;
        _createCapture = createCapture;
        _sinceLastFrame = new GestureTimer(time ?? TimeProvider.System);
    }

    /// <inheritdoc/>
    public string Name { get; }

    /// <summary>
    /// Creates a source for a webcam.
    /// </summary>
    /// <param name="index">The index of the webcam, starting at 0.</param>
    /// <param name="options">The requested resolution and frame rate. The webcam may choose other values.</param>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    /// <returns>The source, which still has to be opened.</returns>
    public static VideoCaptureFrameSource ForWebcam(int index, CameraOptions options, TimeProvider? time = null)
    {
        return new VideoCaptureFrameSource($"webcam {index}", Create, time);

        VideoCapture Create()
        {
            VideoCapture capture = new(index, VideoCaptureAPIs.ANY);
            capture.Set(VideoCaptureProperties.FrameWidth, options.FrameWidth);
            capture.Set(VideoCaptureProperties.FrameHeight, options.FrameHeight);
            capture.Set(VideoCaptureProperties.Fps, options.TargetFps);
            return capture;
        }
    }

    /// <summary>
    /// Creates a source for a network stream, for example from an IP camera.
    /// </summary>
    /// <param name="address">The address of the stream, such as <c>http://192.168.1.50:8080/video</c> or <c>rtsp://...</c>.</param>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    /// <returns>The source, which still has to be opened.</returns>
    public static VideoCaptureFrameSource ForStream(string address, TimeProvider? time = null)
    {
        return new VideoCaptureFrameSource(
            $"stream {GetSafeName(address)}",
            () => new VideoCapture(address, VideoCaptureAPIs.ANY, StreamTimeouts),
            time);
    }

    /// <inheritdoc/>
    public bool Open()
    {
        lock (_lock)
        {
            try
            {
                _capture?.Dispose();
                _capture = null; // Stays empty if creating the new one fails
                _capture = _createCapture();

                bool isOpened = _capture.IsOpened();
                Logger.Information("Opening the {Source}: {Result}", Name, isOpened ? "successful" : "failed");
                return isOpened;
            }
            finally
            {
                // Opening can take several seconds, which must not count as time without frames.
                // After an error, the next attempt also has to wait.
                _sinceLastFrame.Restart();
            }
        }
    }

    /// <inheritdoc/>
    public bool Read(Mat image)
    {
        lock (_lock)
        {
            if (_capture != null && _capture.Read(image))
            {
                _sinceLastFrame.Restart();
                return true;
            }

            if (_sinceLastFrame.Elapsed >= ReconnectDelay)
            {
                Open();
            }

            return false;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        // Another thread may still be waiting for a frame. Releasing the camera at that moment could crash the process.
        if (!_lock.TryEnter(DisposeTimeout))
        {
            Logger.Warning("The {Source} does not respond. Windows releases it when NEXA ends.", Name);
            return;
        }

        try
        {
            _sinceLastFrame.Reset(); // Do not open the source again
            _capture?.Dispose();
            _capture = null;
        }
        finally
        {
            _lock.Exit();
        }
    }

    // The complete address can contain a user name and a password, which must not appear in the log.
    private static string GetSafeName(string address)
    {
        return Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) && !uri.IsFile
            ? $"{uri.Scheme}://{uri.Authority}"
            : Path.GetFileName(address);
    }
}
