using System;
using System.Linq;
using System.Numerics;
using NEXA.TestSupport;
using OpenCvSharp;

namespace NEXA.Tests.Fakes;

/// <summary>
/// Draws simple hands that the real models recognize. The tests therefore do not need photos of people.
/// </summary>
public static class DrawnHand
{
    private static readonly Scalar Skin = new(150, 180, 225);
    private static readonly Scalar Shadow = new(105, 135, 190);

    private static readonly int[] PalmPoints = [0, 1, 2, 5, 9, 13, 17];

    // The base of each finger and its width as a share of the palm size. The thumb is in front of the others.
    private static readonly (int Base, float Width)[] Fingers = [(17, 0.17f), (13, 0.21f), (9, 0.21f), (5, 0.21f), (1, 0.24f)];

    /// <summary>
    /// Draws a hand with its forearm.
    /// </summary>
    /// <param name="image">The image to draw on.</param>
    /// <param name="pose">The pose of the hand. The models recognize open and pointing hands best.</param>
    /// <param name="x">Horizontal position of the palm center in pixels.</param>
    /// <param name="y">Vertical position of the palm center in pixels.</param>
    /// <param name="size">Distance between the wrist and the palm center in pixels.</param>
    /// <param name="isMirrored">Whether to draw the other hand.</param>
    /// <param name="rotation">Clockwise rotation in degrees. It is applied before the hand is mirrored.</param>
    /// <returns>The 21 landmarks of the drawn hand.</returns>
    public static Vector2[] Draw(
        Mat image, HandPose pose, float x, float y, float size = 110, bool isMirrored = false, double rotation = 0)
    {
        Vector2[] points = HandPoses.Create(pose, x, y, size, rotation).SmoothedLandmarks2D;
        if (isMirrored)
        {
            points = Array.ConvertAll(points, point => point with { X = 2 * x - point.X });
        }

        DrawForearm(image, points, size);
        DrawPalm(image, points, size);

        foreach ((int first, float width) in Fingers)
        {
            DrawFinger(image, points[first..(first + 4)], width * size, size);
        }

        return points;
    }

    private static void DrawForearm(Mat image, Vector2[] points, float size)
    {
        Vector2 start = Vector2.Lerp(points[0], points[9], 0.1f);
        Vector2 end = points[0] + (points[0] - points[9]) * 2;
        DrawLine(image, start, end, Shadow, size * 0.66f);
        DrawLine(image, start, end, Skin, size * 0.6f);
    }

    private static void DrawPalm(Mat image, Vector2[] points, float size)
    {
        Point[] outline = Cv2.ConvexHull(PalmPoints.Select(index => ToPoint(points[index])).ToArray());
        foreach ((Scalar color, float width) in new[] { (Shadow, 0.34f), (Skin, 0.28f) })
        {
            Cv2.FillConvexPoly(image, outline, color, LineTypes.AntiAlias);
            Cv2.Polylines(image, [outline], isClosed: true, color, ToWidth(size * width), LineTypes.AntiAlias);
        }

        // The lines of the palm
        Vector2 thumbSide = Vector2.Lerp(points[5], points[2], 0.35f);
        Vector2 otherSide = Vector2.Lerp(points[17], points[0], 0.3f);
        DrawLine(image, Vector2.Lerp(thumbSide, otherSide, 0.05f), Vector2.Lerp(thumbSide, otherSide, 0.9f), Shadow, size * 0.02f);
        DrawLine(image, Vector2.Lerp(points[9], points[0], 0.2f), Vector2.Lerp(points[17], points[0], 0.15f), Shadow, size * 0.02f);
    }

    private static void DrawFinger(Mat image, Vector2[] joints, float width, float size)
    {
        foreach ((Scalar color, float extra) in new[] { (Shadow, 0.05f), (Skin, 0f) })
        {
            for (int i = 1; i < joints.Length; i++)
            {
                DrawLine(image, joints[i - 1], joints[i], color, width + size * extra);
            }
        }

        // The creases at both joints
        for (int i = 1; i < joints.Length - 1; i++)
        {
            Vector2 direction = Vector2.Normalize(joints[i + 1] - joints[i - 1]);
            Vector2 side = new Vector2(-direction.Y, direction.X) * width * 0.35f;
            DrawLine(image, joints[i] - side, joints[i] + side, Shadow, size * 0.015f);
        }
    }

    private static void DrawLine(Mat image, Vector2 from, Vector2 to, Scalar color, float width)
    {
        Cv2.Line(image, ToPoint(from), ToPoint(to), color, ToWidth(width), LineTypes.AntiAlias);
    }

    private static Point ToPoint(Vector2 position)
    {
        return new Point((int)MathF.Round(position.X), (int)MathF.Round(position.Y));
    }

    private static int ToWidth(float width)
    {
        return Math.Max(1, (int)MathF.Round(width));
    }
}
