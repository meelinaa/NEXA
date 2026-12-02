using System;
using System.Threading;
using NEXA.Application.Abstractions;
using Serilog;

namespace NEXA.Infrastructure.Adapters.Output.Brightness;

/// <summary>
/// Sends the brightness to the screens on its own thread, so that a slow screen never holds up the main loop.
/// <para>
/// <b>Only the newest value:</b> While a screen is busy, new values replace each other. The screen then gets the
/// newest one, not every value in between.
/// </para>
/// </summary>
public sealed class BrightnessWorker : IBrightnessSink, IDisposable
{
    private static readonly ILogger Logger = Log.ForContext<BrightnessWorker>();

    private readonly IBrightnessBackend _backend;
    private readonly Lock _lock = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly Thread _thread;
    private int? _pending;
    private int? _brightness;
    private bool _isRead;
    private volatile bool _isDisposed;
    private int _sentCount;

    /// <summary>
    /// Initializes a new instance of the <see cref="BrightnessWorker"/> class.
    /// </summary>
    /// <param name="backend">Reads and writes the brightness of the real screens.</param>
    public BrightnessWorker(IBrightnessBackend backend)
    {
        _backend = backend;
        _thread = new Thread(Run) { IsBackground = true, Name = "NEXA brightness" };
        _thread.Start();
    }

    /// <inheritdoc />
    public int? Brightness
    {
        get
        {
            lock (_lock)
            {
                // The first request reads the brightness in the background. Until then it is unknown.
                if (!_isRead)
                {
                    _isRead = true;
                    _wake.Set();
                }

                return _brightness;
            }
        }
    }

    /// <summary>
    /// Gets how many values were sent to the screens.
    /// </summary>
    public int SentCount => Volatile.Read(ref _sentCount);

    /// <inheritdoc />
    public void SetBrightness(int percent)
    {
        lock (_lock)
        {
            _pending = Math.Clamp(percent, 0, 100);
            _brightness = _pending;
        }

        _wake.Set();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _isDisposed = true;
        _wake.Set();
        _thread.Join(TimeSpan.FromSeconds(2));
        _wake.Dispose();
    }

    private void Run()
    {
        bool hasRead = false;
        while (!_isDisposed)
        {
            _wake.WaitOne();
            if (_isDisposed)
            {
                return;
            }

            try
            {
                if (!hasRead && Volatile.Read(ref _isRead))
                {
                    hasRead = true;
                    int? read = _backend.Read();
                    lock (_lock)
                    {
                        _brightness ??= read;
                    }
                }

                int? next;
                lock (_lock)
                {
                    next = _pending;
                    _pending = null;
                }

                if (next is { } percent)
                {
                    _backend.Write(percent);
                    Interlocked.Increment(ref _sentCount);
                }
            }
            catch (Exception ex)
            {
                // A screen that fails must not end NEXA. The brightness simply stays as it is.
                Logger.Warning(ex, "The brightness could not be changed");
            }
        }
    }
}

/// <summary>
/// Reads and writes the brightness of the real screens. It may be slow.
/// </summary>
public interface IBrightnessBackend
{
    /// <summary>
    /// Reads the brightness of the first screen that supports it.
    /// </summary>
    /// <returns>The brightness in percent, or <c>null</c> if no screen supports it.</returns>
    int? Read();

    /// <summary>
    /// Sets the brightness of all screens that support it.
    /// </summary>
    /// <param name="percent">The brightness from 0 to 100 percent.</param>
    void Write(int percent);
}
