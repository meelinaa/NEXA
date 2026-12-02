using System;
using System.Numerics;
using NEXA.Domain.Timing;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures.Brightness;

/// <summary>
/// Turns an L of the left hand into a dial for the brightness of the screen, like the right hand does for the volume.
/// <para>
/// <b>Left and right:</b> The model reports which hand it sees, but it sometimes confuses them. A wrong side only
/// means that the other dial turns.
/// </para>
/// </summary>
public sealed class BrightnessDetector
{
    /// <summary>
    /// The smallest change in percent that is sent to the screen. Screens react slowly to many small changes.
    /// </summary>
    public const int MinStep = 2;

    private readonly PoseTolerance _pose;
    private double _baselineAngle;
    private int _baseline;

    /// <summary>
    /// Initializes a new instance of the <see cref="BrightnessDetector"/> class.
    /// </summary>
    /// <param name="time">Optional source of the time. The system time is used by default.</param>
    public BrightnessDetector(TimeProvider? time = null)
    {
        _pose = new PoseTolerance(time ?? TimeProvider.System);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the gesture is switched on.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets a value indicating whether the dial is turned at the moment.
    /// </summary>
    public bool IsActive { get; private set; }

    /// <summary>
    /// Gets the brightness that was sent last, in percent.
    /// </summary>
    public int Brightness { get; private set; }

    /// <summary>
    /// Gets the center of the dial in camera pixels.
    /// </summary>
    public Vector2 DialCenter { get; private set; }

    /// <summary>
    /// Checks whether a hand is an L of the left hand.
    /// </summary>
    /// <param name="hand">The hand.</param>
    /// <returns><c>true</c> for a left L.</returns>
    public static bool IsLeftL(TrackedHand hand) => hand.Gesture == HandGesture.L && hand.Handedness == "Left";

    /// <summary>
    /// Updates the dial with the hand of the current frame.
    /// </summary>
    /// <param name="hand">The primary hand, or <c>null</c> if there is none.</param>
    /// <param name="current">The brightness of the screen in percent, or <c>null</c> if it is unknown.</param>
    /// <returns>The new brightness in percent, or <c>null</c> if it stays the same.</returns>
    public int? Update(TrackedHand? hand, int? current)
    {
        bool isLeftL = Enabled && hand != null && IsLeftL(hand);
        if (!_pose.Update(isLeftL))
        {
            Reset();
            return null;
        }

        if (!isLeftL)
        {
            return null; // A short interruption
        }

        DialCenter = hand!.SmoothedLandmarks2D[9];
        double angle = RotaryDial.GetAngle(hand);
        if (!IsActive)
        {
            IsActive = true;
            _baselineAngle = angle;
            _baseline = Math.Clamp(current ?? 50, 0, 100);
            Brightness = _baseline;
            return null;
        }

        double rotation = RotaryDial.GetRotation(angle, _baselineAngle);
        int target = (int)Math.Round(Math.Clamp(_baseline + rotation / RotaryDial.FullRangeDegrees * 100.0, 0.0, 100.0));
        bool reachedTheEnd = target is 0 or 100 && target != Brightness;
        if (Math.Abs(target - Brightness) < MinStep && !reachedTheEnd)
        {
            return null;
        }

        Brightness = target;
        return target;
    }

    /// <summary>
    /// Ends the turning. The next L starts with the brightness of the screen at that time.
    /// </summary>
    public void Reset()
    {
        _pose.Reset();
        IsActive = false;
    }
}
