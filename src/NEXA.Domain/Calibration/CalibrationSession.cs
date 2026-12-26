using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Calibration;

/// <summary>
/// Measures how far the hand reaches and how much it trembles: the user points at the four corners one after
/// another and holds the hand still for a moment at each.
/// </summary>
/// <param name="time">The source of the time.</param>
public sealed class CalibrationSession(TimeProvider time)
{
    /// <summary>
    /// How long the hand must be held still at each corner.
    /// </summary>
    public static readonly TimeSpan HoldTime = TimeSpan.FromMilliseconds(1500);

    /// <summary>
    /// How far the fingertip may move away from the middle of the hold, in palm sizes. Trembling stays far below it.
    /// </summary>
    public const double MaxMovement = 0.35;

    private readonly GestureTimer _hold = new(time);
    private readonly List<Vector2> _samples = [];
    private readonly List<CornerMeasurement> _corners = [];

    /// <summary>
    /// Gets a value indicating whether the session is running.
    /// </summary>
    public bool IsRunning { get; private set; }

    /// <summary>
    /// Gets the corner to point at now, or <c>null</c> if the session is not running.
    /// </summary>
    public CalibrationCorner? CurrentCorner => IsRunning ? (CalibrationCorner)_corners.Count : null;

    /// <summary>
    /// Gets how far the hold at the current corner has progressed, from 0 to 1.
    /// </summary>
    public float Progress => _hold.IsRunning ? (float)Math.Min(1.0, _hold.Elapsed / HoldTime) : 0f;

    /// <summary>
    /// Gets the result of the last finished session, or <c>null</c>.
    /// </summary>
    public CalibrationResult? Result { get; private set; }

    /// <summary>
    /// Starts a new session with the top left corner.
    /// </summary>
    public void Start()
    {
        IsRunning = true;
        Result = null;
        _corners.Clear();
        RestartHold();
    }

    /// <summary>
    /// Stops the session without a result.
    /// </summary>
    public void Cancel()
    {
        IsRunning = false;
        RestartHold();
    }

    /// <summary>
    /// Updates the session with the hand of the current frame.
    /// </summary>
    /// <param name="hand">The primary hand, or <c>null</c> if there is none.</param>
    /// <param name="frameWidth">The width of the camera image.</param>
    /// <param name="frameHeight">The height of the camera image.</param>
    /// <returns><c>true</c> if the session has just finished.</returns>
    public bool Update(TrackedHand? hand, int frameWidth, int frameHeight)
    {
        if (!IsRunning || hand == null || HandShape.Of(hand).Index != FingerState.Extended)
        {
            RestartHold();
            return false;
        }

        Vector2 tip = hand.SmoothedLandmarks2D[8];
        if (!IsInCorner(tip, CurrentCorner!.Value, frameWidth, frameHeight))
        {
            RestartHold();
            return false;
        }

        // A hand that moves away starts the hold again. Trembling around the same point is what is measured.
        if (_samples.Count > 0 && Vector2.Distance(tip, Average(_samples)) > MaxMovement * Math.Max(1.0, hand.PalmSize))
        {
            RestartHold();
        }

        if (!_hold.IsRunning)
        {
            _hold.Restart();
        }

        _samples.Add(tip);
        if (_hold.IsWithin(HoldTime))
        {
            return false;
        }

        Vector2 middle = Average(_samples);
        double spread = Math.Sqrt(_samples.Average(sample => Vector2.DistanceSquared(sample, middle)));
        _corners.Add(new CornerMeasurement(middle, spread / Math.Max(1.0, hand.PalmSize)));
        RestartHold();

        if (_corners.Count < 4)
        {
            return false;
        }

        IsRunning = false;
        Result = CalibrationResult.FromMeasurements(_corners, frameWidth, frameHeight);
        return true;
    }

    // The corner must lie in its quarter of the image, so that a hand on the way does not count
    private static bool IsInCorner(Vector2 tip, CalibrationCorner corner, int frameWidth, int frameHeight)
    {
        bool left = tip.X < frameWidth / 2f;
        bool top = tip.Y < frameHeight / 2f;
        return corner switch
        {
            CalibrationCorner.TopLeft => left && top,
            CalibrationCorner.TopRight => !left && top,
            CalibrationCorner.BottomRight => !left && !top,
            CalibrationCorner.BottomLeft => left && !top,
            _ => false
        };
    }

    private static Vector2 Average(List<Vector2> points)
    {
        Vector2 sum = Vector2.Zero;
        foreach (Vector2 point in points)
        {
            sum += point;
        }

        return sum / points.Count;
    }

    private void RestartHold()
    {
        _hold.Reset();
        _samples.Clear();
    }
}

/// <summary>
/// A corner of the area that the hand can reach.
/// </summary>
public enum CalibrationCorner
{
    /// <summary>The top left corner.</summary>
    TopLeft,

    /// <summary>The top right corner.</summary>
    TopRight,

    /// <summary>The bottom right corner.</summary>
    BottomRight,

    /// <summary>The bottom left corner.</summary>
    BottomLeft
}

/// <summary>
/// What was measured at one corner.
/// </summary>
/// <param name="Position">The middle of the fingertip in camera pixels.</param>
/// <param name="Tremor">How much the fingertip trembled, as the standard deviation in palm sizes.</param>
public readonly record struct CornerMeasurement(Vector2 Position, double Tremor);
