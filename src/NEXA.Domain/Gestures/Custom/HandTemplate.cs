using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NEXA.Domain.Gestures.Desktop;
using NEXA.Domain.Tracking.Hand;

namespace NEXA.Domain.Gestures.Custom;

/// <summary>
/// The shape of a hand as 21 points, independent of the size and the position of the hand. Own gestures are saved as
/// such a template.
/// </summary>
/// <param name="Points">42 numbers: x and y of each point, relative to the palm center and in palm sizes.</param>
public sealed record HandTemplate(float[] Points)
{
    /// <summary>
    /// The largest average distance of the points to a template that still counts as the same shape, in palm sizes.
    /// </summary>
    public const double MatchDistance = 0.15;

    /// <summary>
    /// The smallest average distance between two templates. Closer ones could trigger each other.
    /// </summary>
    public const double MinDistanceBetween = 0.3;

    /// <summary>
    /// The number of frames for a new template.
    /// </summary>
    public const int FramesToRecord = 20;

    /// <summary>
    /// Returns the points of a hand relative to its palm center, in palm sizes.
    /// </summary>
    /// <param name="hand">The hand.</param>
    /// <returns>42 numbers: x and y of each point.</returns>
    public static float[] Normalize(TrackedHand hand)
    {
        Vector2 center = hand.SmoothedLandmarks2D[9];
        float size = (float)Math.Max(1.0, hand.PalmSize);
        float[] points = new float[42];
        for (int i = 0; i < 21; i++)
        {
            Vector2 point = (hand.SmoothedLandmarks2D[i] - center) / size;
            points[2 * i] = point.X;
            points[2 * i + 1] = point.Y;
        }

        return points;
    }

    /// <summary>
    /// Creates a template from several frames of the same shape.
    /// </summary>
    /// <param name="hands">The hands of the frames.</param>
    /// <returns>The average shape.</returns>
    public static HandTemplate FromHands(IReadOnlyList<TrackedHand> hands)
    {
        float[] sum = new float[42];
        foreach (TrackedHand hand in hands)
        {
            float[] points = Normalize(hand);
            for (int i = 0; i < sum.Length; i++)
            {
                sum[i] += points[i];
            }
        }

        return new HandTemplate([.. sum.Select(value => value / hands.Count)]);
    }

    /// <summary>
    /// Checks whether a shape must not become an own gesture, because a gesture of NEXA already uses it.
    /// </summary>
    /// <param name="hand">A hand with the shape.</param>
    /// <returns>The reason, or <c>null</c> if the shape is free.</returns>
    public static string? GetConflict(TrackedHand hand)
    {
        if (hand.Gesture is not (HandGesture.Other or HandGesture.Unknown))
        {
            return $"NEXA already uses this shape ({hand.Gesture})";
        }

        // Three fingers are no gesture of the classifier, but the desktop switch uses them.
        // A fist with the thumb to the side is always a fist for the classifier, so the first check covers it.
        return DesktopSwipeDetector.HasThreeFingers(hand) ? "NEXA already uses three fingers to switch the desktop" : null;
    }

    /// <summary>
    /// Returns the average distance of the points of a hand to this template.
    /// </summary>
    /// <param name="hand">The hand.</param>
    /// <returns>The distance in palm sizes.</returns>
    public double DistanceTo(TrackedHand hand) => DistanceTo(Normalize(hand));

    /// <summary>
    /// Returns the average distance between two templates.
    /// </summary>
    /// <param name="other">The other template.</param>
    /// <returns>The distance in palm sizes.</returns>
    public double DistanceTo(HandTemplate other) => DistanceTo(other.Points);

    private double DistanceTo(float[] points)
    {
        double sum = 0;
        for (int i = 0; i < 21; i++)
        {
            sum += Math.Sqrt(Square(Points[2 * i] - points[2 * i]) + Square(Points[2 * i + 1] - points[2 * i + 1]));
        }

        return sum / 21;
    }

    private static double Square(double value) => value * value;
}
