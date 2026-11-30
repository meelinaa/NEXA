using System;
using System.Numerics;
using NEXA.Domain.Tracking.Hand;
using NEXA.Infrastructure.Vision.Detection;

namespace NEXA.Infrastructure.Vision.Hand;

/// <summary>
/// The position, size and direction of a palm. It shows how well a part of the image fits a hand.
/// </summary>
/// <param name="Center">The middle between the wrist and the base of the middle finger.</param>
/// <param name="Size">The distance between these two points in pixels.</param>
/// <param name="Angle">The direction from the wrist to the middle finger in radians.</param>
internal readonly record struct PalmPose(Vector2 Center, float Size, double Angle)
{
    /// <summary>
    /// Determines the pose of a palm.
    /// </summary>
    /// <param name="palm">The palm.</param>
    /// <returns>The pose.</returns>
    public static PalmPose Of(PalmDetectionResult palm)
    {
        return Create(
            new Vector2(palm.Keypoints[0].X, palm.Keypoints[0].Y),
            new Vector2(palm.Keypoints[2].X, palm.Keypoints[2].Y));
    }

    /// <summary>
    /// Determines the pose of a hand.
    /// </summary>
    /// <param name="hand">The hand.</param>
    /// <returns>The pose.</returns>
    public static PalmPose Of(HandLandmarkResult hand)
    {
        return Create(hand.Landmarks2D[0], hand.Landmarks2D[9]);
    }

    /// <summary>
    /// Returns whether another pose is similar.
    /// </summary>
    /// <param name="other">The other pose.</param>
    /// <param name="tolerance">The largest accepted difference. For example, 0.1 allows a distance of 10 % of the palm
    /// size, a 10 % difference in size and a rotation of 0.1 radians (about 6 degrees).</param>
    /// <returns><c>true</c> if all differences are small enough.</returns>
    public bool IsSimilarTo(PalmPose other, double tolerance)
    {
        double rotation = Math.Abs(Math.IEEERemainder(Angle - other.Angle, 2 * Math.PI));

        return Vector2.Distance(Center, other.Center) <= Size * tolerance &&
               Math.Abs(other.Size - Size) <= Size * tolerance &&
               rotation <= tolerance;
    }

    private static PalmPose Create(Vector2 wrist, Vector2 middleFinger)
    {
        Vector2 direction = middleFinger - wrist;
        return new PalmPose((wrist + middleFinger) / 2f, direction.Length(), Math.Atan2(direction.Y, direction.X));
    }
}
