using System.Drawing;
using System.Numerics;

namespace NEXA.Domain.Tracking.Hand;

/// <summary>
/// Data container holding raw inference results from the Stage 2 Hand Landmark Estimator model.
/// <para>
/// <b>What it is:</b> The direct output of <see cref="HandLandmarkEstimator"/> containing all 21 localized finger joints in 2D and 3D space.
/// </para>
/// <para>
/// <b>What it does:</b> Stores camera-space pixel coordinates, metric 3D coordinates, bounding box regions,
/// hand presence confidence, and left/right handedness classification.
/// </para>
/// <para>
/// <b>Why it is used:</b> Acts as the standardized raw input to the temporal OneEuroFilter and gesture classification layers.
/// </para>
/// <para>
/// <b>Consequence:</b> Provides the complete anatomical model of the hand for rendering and gesture analysis.
/// </para>
/// </summary>
public class HandLandmarkResult
{
    /// <summary>
    /// The 21 hand landmarks in 3D camera coordinates:
    /// <list type="bullet">
    /// <item><description>X, Y: Normalized coordinates mapped back to original image pixel space.</description></item>
    /// <item><description>Z: Depth relative to the wrist (in normalized image units; negative values mean closer to camera).</description></item>
    /// </list>
    /// </summary>
    public Vector3[] Landmarks { get; set; } = new Vector3[21];

    /// <summary>
    /// The 21 hand landmarks projected onto the 2D image plane in camera frame pixel coordinates (X, Y).
    /// </summary>
    public Vector2[] Landmarks2D { get; set; } = new Vector2[21];

    /// <summary>
    /// The tight rectangular bounding box tightly enclosing all 21 finger landmarks in pixel coordinates.
    /// </summary>
    public RectangleF BoundingBox { get; set; }

    /// <summary>
    /// The hand presence confidence probability score (0.0f to 1.0f).
    /// Low confidence indicates the cropped area does not contain a valid hand.
    /// </summary>
    public float Confidence { get; set; }

    /// <summary>
    /// Probability score for handedness (0.0f = definitely Left Hand, 1.0f = definitely Right Hand).
    /// </summary>
    public float HandednessScore { get; set; }

    /// <summary>
    /// Handedness classification string ("Right" or "Left") derived from <see cref="HandednessScore"/>.
    /// </summary>
    public string Handedness => HandednessScore > 0.5f ? "Right" : "Left";
}
