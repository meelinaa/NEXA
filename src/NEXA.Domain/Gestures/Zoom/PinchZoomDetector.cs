using System;
using System.Collections.Generic;
using System.Numerics;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures.Zoom;

/// <summary>
/// Recognizes two pinching hands that move apart or together, which zooms in or out.
/// <para>
/// <b>Distance:</b> The distance between the two pinches is measured in palm sizes, so it does not matter how far the
/// user is from the camera. Each <see cref="StepDistance"/> is one zoom step.
/// </para>
/// </summary>
public sealed class PinchZoomDetector
{
    /// <summary>
    /// The change of distance for one zoom step, in palm sizes.
    /// </summary>
    public const double StepDistance = 0.4;

    /// <summary>
    /// The most zoom steps in one frame. More would come from a jump of the hand tracking, not from a movement.
    /// </summary>
    public const int MaxStepsPerFrame = 2;

    /// <summary>
    /// How long both hands must pinch before the zoom starts.
    /// </summary>
    public static readonly TimeSpan StartTime = TimeSpan.FromMilliseconds(150);

    private readonly GestureTimer _bothPinching;
    private double? _reference;

    /// <summary>
    /// Initializes a new instance of the <see cref="PinchZoomDetector"/> class.
    /// </summary>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    public PinchZoomDetector(TimeProvider? time = null)
    {
        TimeProvider source = time ?? TimeProvider.System;
        _bothPinching = new GestureTimer(source);
        SinceLastZoom = new GestureTimer(source);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the gesture is switched on.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets a value indicating whether two hands pinch at the moment.
    /// </summary>
    public bool IsPinching { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the zoom has started.
    /// </summary>
    public bool IsZooming => _reference != null;

    /// <summary>
    /// Gets the two pinch points of the last frame with two pinching hands.
    /// </summary>
    public (Vector2 First, Vector2 Second) Points { get; private set; }

    /// <summary>
    /// Gets the zoom steps since the zoom started. Positive values zoom in.
    /// </summary>
    public int TotalSteps { get; private set; }

    /// <summary>
    /// Gets the time since the last zoom step.
    /// </summary>
    public GestureTimer SinceLastZoom { get; }

    /// <summary>
    /// Checks whether the thumb and the index finger of a hand touch.
    /// </summary>
    /// <param name="hand">The hand.</param>
    /// <returns><c>true</c> for a pinch.</returns>
    public static bool IsPinch(TrackedHand hand) => hand.Gesture is HandGesture.Pinch or HandGesture.PinchClosed;

    /// <summary>
    /// Returns the point between the tips of the thumb and the index finger.
    /// </summary>
    /// <param name="hand">The hand.</param>
    /// <returns>The pinch point in pixels.</returns>
    public static Vector2 GetPinchPoint(TrackedHand hand) => (hand.SmoothedLandmarks2D[4] + hand.SmoothedLandmarks2D[8]) / 2f;

    /// <summary>
    /// Updates the gesture with the hands of the current frame.
    /// </summary>
    /// <param name="hands">All visible hands.</param>
    /// <returns>The zoom steps of this frame. Positive values zoom in, 0 changes nothing.</returns>
    public int Update(IReadOnlyList<TrackedHand> hands)
    {
        IsPinching = Enabled && hands.Count == 2 && IsPinch(hands[0]) && IsPinch(hands[1]);
        if (!IsPinching)
        {
            Reset();
            return 0;
        }

        Points = (GetPinchPoint(hands[0]), GetPinchPoint(hands[1]));
        double palmSize = Math.Max(1.0, (hands[0].PalmSize + hands[1].PalmSize) / 2);
        double distance = Vector2.Distance(Points.First, Points.Second) / palmSize;

        if (!_bothPinching.IsRunning)
        {
            _bothPinching.Restart();
        }

        if (_bothPinching.IsWithin(StartTime))
        {
            return 0;
        }

        if (_reference is not { } reference)
        {
            _reference = distance;
            TotalSteps = 0;
            return 0;
        }

        int steps = (int)((distance - reference) / StepDistance);
        if (steps == 0)
        {
            return 0;
        }

        // A jump is not followed, but the new distance counts from now on
        _reference = distance - ((distance - reference) % StepDistance);
        steps = Math.Clamp(steps, -MaxStepsPerFrame, MaxStepsPerFrame);
        TotalSteps += steps;
        SinceLastZoom.Restart();
        return steps;
    }

    /// <summary>
    /// Ends the zoom. A new zoom starts with the distance at that time.
    /// </summary>
    public void Reset()
    {
        IsPinching = false;
        _reference = null;
        _bothPinching.Reset();
    }
}
