using System;
using System.Linq;
using NEXA.Domain.Tracking.Hand;
using OpenCvSharp;

namespace NEXA.Infrastructure.Vision.Detection;

/// <summary>
/// Describes where a palm is. The palm detector finds it, or it is calculated from known hand landmarks.
/// <para>
/// <b>What it is:</b> A localized detection candidate for a human palm within a camera frame.
/// </para>
/// <para>
/// <b>What it does:</b> Encapsulates the 2D bounding box, the 7 foundational anatomical palm keypoints,
/// and the classification confidence score calculated by <see cref="PalmDetector"/>.
/// </para>
/// <para>
/// <b>Why it is used:</b> Provides the geometric boundary and orientation angle required by the Stage 2
/// <c>HandLandmarkEstimator</c> to crop and align the hand region of interest (ROI) before predicting 21 3D joint landmarks.
/// </para>
/// <para>
/// <b>Consequence:</b> Enables robust hand tracking by isolating the hand region from background clutter.
/// </para>
/// </summary>
public class PalmDetectionResult
{
    /// <summary>
    /// The hand landmarks that match the keypoints. In test photos with 10 hands, each keypoint was closest to this
    /// landmark, with an average distance of 0.06 to 0.19 palm sizes.
    /// </summary>
    private static readonly int[] MatchingLandmarks = [0, 5, 9, 13, 17, 1, 2];

    /// <summary>
    /// The rectangular bounding box enclosing the palm in original frame pixel coordinates (X, Y, Width, Height).
    /// </summary>
    public Rect2f Box { get; set; }

    /// <summary>
    /// The 7 foundational palm keypoints in pixel coordinates:
    /// <list type="number">
    /// <item><description>Wrist center</description></item>
    /// <item><description>Index finger MCP knuckle</description></item>
    /// <item><description>Middle finger MCP knuckle</description></item>
    /// <item><description>Ring finger MCP knuckle</description></item>
    /// <item><description>Pinky finger MCP knuckle</description></item>
    /// <item><description>Thumb CMC joint, near the wrist</description></item>
    /// <item><description>Thumb MCP knuckle</description></item>
    /// </list>
    /// Used to calculate hand orientation angle (rotation) and palm scale.
    /// </summary>
    public Point2f[] Keypoints { get; set; } = new Point2f[7];

    /// <summary>
    /// The Sigmoid confidence probability score (ranging from 0.0f to 1.0f) representing the model's certainty that a palm is present.
    /// </summary>
    public float Score { get; set; }

    /// <summary>
    /// Gets a value indicating whether this palm was calculated from landmarks. Otherwise, a search found it.
    /// </summary>
    public bool IsFromLandmarks { get; private init; }

    /// <summary>
    /// Calculates the palm of a known hand. In the next frame, the hand can then be found without searching for it.
    /// </summary>
    /// <param name="hand">The hand with its landmarks.</param>
    /// <returns>The palm.</returns>
    public static PalmDetectionResult FromLandmarks(HandLandmarkResult hand)
    {
        Point2f[] keypoints = Array.ConvertAll(
            MatchingLandmarks,
            index => new Point2f(hand.Landmarks2D[index].X, hand.Landmarks2D[index].Y));

        float left = keypoints.Min(point => point.X);
        float top = keypoints.Min(point => point.Y);
        float width = keypoints.Max(point => point.X) - left;
        float height = keypoints.Max(point => point.Y) - top;

        return new PalmDetectionResult
        {
            Keypoints = keypoints,
            Box = new Rect2f(left, top, Math.Max(1f, width), Math.Max(1f, height)),
            Score = hand.Confidence,
            IsFromLandmarks = true
        };
    }
}
