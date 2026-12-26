using System;
using NEXA.Domain.Timing;

namespace NEXA.Engine;

/// <summary>
/// Calculates how many frames are processed per second. The value is updated every half second, so that it stays readable.
/// </summary>
internal sealed class FrameRateCounter
{
    private static readonly TimeSpan UpdateInterval = TimeSpan.FromMilliseconds(500);

    private readonly GestureTimer _timer;
    private int _frames;
    private double _framesPerSecond;

    /// <summary>
    /// Initializes a new instance of the <see cref="FrameRateCounter"/> class.
    /// </summary>
    /// <param name="time">The source of the time.</param>
    public FrameRateCounter(TimeProvider time)
    {
        _timer = new GestureTimer(time);
    }

    /// <summary>
    /// Counts a frame.
    /// </summary>
    /// <returns>The current frames per second, or 0 until the first interval is over.</returns>
    public double Update()
    {
        if (!_timer.IsRunning)
        {
            _timer.Restart(); // The first frame only starts the measurement
            return 0;
        }

        _frames++;
        if (_timer.Elapsed >= UpdateInterval)
        {
            _framesPerSecond = _frames / _timer.Elapsed.TotalSeconds;
            _frames = 0;
            _timer.Restart();
        }

        return _framesPerSecond;
    }
}
