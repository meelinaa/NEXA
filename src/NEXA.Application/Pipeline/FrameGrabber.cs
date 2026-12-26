using System;
using System.Threading;
using NEXA.Application.Abstractions;
using OpenCvSharp;
using Serilog;

namespace NEXA.Application.Pipeline;

/// <summary>
/// Reads the video source on its own thread, so that the main loop always gets the newest frame.
/// <para>
/// <b>Why it exists:</b> If processing a frame takes longer than the camera needs for the next one, unread frames
/// pile up in the camera driver, and NEXA reacts late. This class skips them instead. A video source that does not
/// respond also cannot freeze the window.
/// </para>
/// <para>
/// <b>How it works:</b> There are only three images (triple buffering). One is being filled, one holds the newest
/// frame, and one is being processed. They are swapped instead of copied, so new frames do not need new memory.
/// </para>
/// </summary>
public sealed class FrameGrabber : IDisposable
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan DefaultStopTimeout = TimeSpan.FromSeconds(3);
    private static readonly ILogger Logger = Log.ForContext<FrameGrabber>();

    private readonly IFrameSource _source;
    private readonly Thread _thread;
    private readonly TimeSpan _stopTimeout;
    private readonly object _lock = new(); // Monitor.Wait does not support the newer Lock type
    private Mat _newest = new();
    private bool _hasNewFrame;
    private bool _hasLoggedError;
    private volatile bool _isStopping;

    /// <summary>
    /// Initializes a new instance of the <see cref="FrameGrabber"/> class and starts reading.
    /// </summary>
    /// <param name="source">The opened video source. It must stay open until the frame grabber has been disposed.</param>
    /// <param name="stopTimeout">Optional longest time to wait for the source when stopping. The default is 3 seconds.</param>
    public FrameGrabber(IFrameSource source, TimeSpan? stopTimeout = null)
    {
        _source = source;
        _stopTimeout = stopTimeout ?? DefaultStopTimeout;
        _thread = new Thread(ReadFrames) { Name = "NEXA frame grabber", IsBackground = true };
        _thread.Start();
    }

    /// <summary>
    /// Waits for a frame that has not been handed over yet.
    /// </summary>
    /// <param name="frame">The image of the previous frame. It is reused and swapped for the newest frame.</param>
    /// <param name="timeout">The longest time to wait.</param>
    /// <returns><c>true</c> if there was a new frame. Otherwise, <paramref name="frame"/> stays the same.</returns>
    public bool TryGetNewest(ref Mat frame, TimeSpan timeout)
    {
        lock (_lock)
        {
            if (!_hasNewFrame)
            {
                Monitor.Wait(_lock, timeout);
            }

            if (!_hasNewFrame)
            {
                return false;
            }

            (frame, _newest) = (_newest, frame);
            _hasNewFrame = false;
            return true;
        }
    }

    /// <summary>
    /// Stops reading. The video source is not disposed.
    /// </summary>
    public void Dispose()
    {
        _isStopping = true;

        if (_thread.Join(_stopTimeout))
        {
            _newest.Dispose();
        }
        else
        {
            // The thread may still use the images. It does not keep the app running, because it is a background thread.
            Logger.Warning("The video source does not respond. The frame grabber could not be stopped.");
        }
    }

    private void ReadFrames()
    {
        Mat current = new();

        while (!_isStopping)
        {
            if (!TryRead(current))
            {
                Thread.Sleep(RetryDelay); // Without this pause, a source without frames would keep a CPU core busy
                continue;
            }

            lock (_lock)
            {
                (current, _newest) = (_newest, current);
                _hasNewFrame = true;
                Monitor.Pulse(_lock);
            }
        }

        current.Dispose();
    }

    private bool TryRead(Mat frame)
    {
        try
        {
            if (!_source.Read(frame) || frame.Empty())
            {
                return false;
            }

            _hasLoggedError = false;
            return true;
        }
        catch (Exception ex)
        {
            // An unhandled exception on this thread would end the app. Repeated errors are only logged once.
            if (!_hasLoggedError)
            {
                _hasLoggedError = true;
                Logger.Error(ex, "Reading from the video source failed");
            }

            return false;
        }
    }
}
