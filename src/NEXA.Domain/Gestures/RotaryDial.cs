using System;
using System.Numerics;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures;

/// <summary>
/// Turns the index finger of an L into a dial, like the knob of a radio. The volume and the brightness use it.
/// </summary>
public static class RotaryDial
{
    /// <summary>
    /// Smaller changes of the angle are ignored, so that a trembling hand does not change anything.
    /// </summary>
    public const double DeadZoneDegrees = 2.0;

    /// <summary>
    /// The rotation that changes the value from 0 to 100 %.
    /// </summary>
    public const double FullRangeDegrees = 75.0;

    /// <summary>
    /// Returns the direction of the index finger. 0 is to the right, -90 is up and 90 is down.
    /// </summary>
    /// <param name="hand">The hand.</param>
    /// <returns>The angle in degrees.</returns>
    public static double GetAngle(TrackedHand hand)
    {
        Vector2 finger = hand.SmoothedLandmarks2D[8] - hand.SmoothedLandmarks2D[5];
        return Math.Atan2(finger.Y, finger.X) * 180.0 / Math.PI;
    }

    /// <summary>
    /// Returns the rotation since the start, between -180 and 180 degrees. Small rotations count as 0.
    /// </summary>
    /// <param name="angle">The current angle in degrees.</param>
    /// <param name="baseline">The angle at the start in degrees.</param>
    /// <returns>The rotation in degrees. Positive values turn clockwise.</returns>
    public static double GetRotation(double angle, double baseline)
    {
        double rotation = angle - baseline;
        while (rotation > 180.0)
        {
            rotation -= 360.0;
        }

        while (rotation < -180.0)
        {
            rotation += 360.0;
        }

        return Math.Abs(rotation) < DeadZoneDegrees ? 0.0 : rotation;
    }
}
