using System;
using System.Collections.Generic;
using System.Numerics;
using NEXA.Domain.Gestures.Mouse;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures.Drawing;

/// <summary>
/// Draws lines in the air: while the thumb and the index finger touch, the point between them draws. An open hand
/// held still for a moment erases everything.
/// <para>
/// <b>Smooth lines:</b> The hand points are already smoothed by the 1€ filter of the hand tracking. Points that are
/// very close to the previous one are left out.
/// </para>
/// </summary>
public sealed class AirDrawing
{
    /// <summary>
    /// The shortest distance between two points of a line, in pixels of the camera image.
    /// </summary>
    public const float MinPointDistance = 2f;

    /// <summary>
    /// The most points of all lines together. Older lines are removed first.
    /// </summary>
    public const int MaxPoints = 20_000;

    /// <summary>
    /// How long the open hand must be held to erase everything.
    /// </summary>
    public static readonly TimeSpan EraseHold = TimeSpan.FromMilliseconds(600);

    private readonly List<List<Vector2>> _lines = [];
    private readonly GestureTimer _open;
    private bool _isDrawing;
    private int _pointCount;

    /// <summary>
    /// Initializes a new instance of the <see cref="AirDrawing"/> class.
    /// </summary>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    public AirDrawing(TimeProvider? time = null)
    {
        _open = new GestureTimer(time ?? TimeProvider.System);
    }

    /// <summary>
    /// Gets the lines in pixels of the camera image.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<Vector2>> Lines => _lines;

    /// <summary>
    /// Gets a value indicating whether a line is being drawn at the moment.
    /// </summary>
    public bool IsDrawing => _isDrawing;

    /// <summary>
    /// Gets how far the erasing has progressed, from 0 to 1.
    /// </summary>
    public float EraseProgress => _open.IsRunning ? (float)Math.Min(1.0, _open.Elapsed / EraseHold) : 0f;

    /// <summary>
    /// Updates the drawing with the hand of the current frame.
    /// </summary>
    /// <param name="hand">The primary hand, or <c>null</c> if there is none.</param>
    public void Update(TrackedHand? hand)
    {
        if (hand == null)
        {
            Suspend();
            return;
        }

        UpdateErase(HandShape.Of(hand).IsOpen);

        // A line starts with a pinch. In a fist, the thumb also lies near the index finger, but it must not draw.
        double palmSize = Math.Max(1.0, hand.PalmSize);
        double limit = _isDrawing ? PinchButtonDetector.ReleaseDistance : PinchButtonDetector.TouchDistance;
        bool canStart = hand.Gesture is HandGesture.Pinch or HandGesture.PinchClosed;
        if (hand.Distance(4, 8) >= palmSize * limit || (!_isDrawing && !canStart))
        {
            _isDrawing = false;
            return;
        }

        Vector2 point = (hand.SmoothedLandmarks2D[4] + hand.SmoothedLandmarks2D[8]) / 2f;
        if (!_isDrawing)
        {
            _isDrawing = true;
            _lines.Add([]);
        }

        List<Vector2> line = _lines[^1];
        if (line.Count == 0 || Vector2.Distance(line[^1], point) >= MinPointDistance)
        {
            line.Add(point);
            _pointCount++;
            RemoveOldLines();
        }
    }

    /// <summary>
    /// Ends the current line. The lines stay.
    /// </summary>
    public void Suspend()
    {
        _isDrawing = false;
        _open.Reset();
    }

    /// <summary>
    /// Erases all lines.
    /// </summary>
    public void Clear()
    {
        _lines.Clear();
        _pointCount = 0;
        _isDrawing = false;
    }

    private void UpdateErase(bool isOpen)
    {
        if (!isOpen)
        {
            _open.Reset();
            return;
        }

        if (!_open.IsRunning)
        {
            _open.Restart();
        }

        if (!_open.IsWithin(EraseHold))
        {
            Clear();
            _open.Reset();
        }
    }

    private void RemoveOldLines()
    {
        while (_pointCount > MaxPoints && _lines.Count > 1)
        {
            _pointCount -= _lines[0].Count;
            _lines.RemoveAt(0);
        }
    }
}
