using System;
using System.Drawing;
using System.Numerics;

namespace NEXA.Domain.Tracking.Hand;

/// <summary>
/// High-level domain entity representing an actively tracked hand instance.
/// <para>
/// <b>What it is:</b> The fully processed state of a single human hand within a frame.
/// </para>
/// <para>
/// <b>What it does:</b>
/// <list type="bullet">
/// <item><description>Holds both raw model landmark estimations and OneEuroFilter-smoothed 2D/3D coordinates.</description></item>
/// <item><description>Stores the recognized pose of the hand.</description></item>
/// <item><description>Provides geometric helper functions for Euclidean distance calculations between joints.</description></item>
/// </list>
/// </para>
/// <para>
/// <b>Why it is used:</b> Serves as the single source of truth for all downstream controllers (mouse, scroll, virtual object).
/// </para>
/// <para>
/// <b>Consequence:</b> Controllers interact with clean, filtered hand data rather than raw model outputs.
/// </para>
/// </summary>
public class TrackedHand
{
    /// <summary>
    /// The raw inference results produced directly by the ONNX <see cref="HandLandmarkEstimator"/>.
    /// </summary>
    public HandLandmarkResult RawResult { get; set; } = new();

    /// <summary>
    /// The 21 hand landmarks smoothed by <see cref="NEXA.Domain.Filter.OneEuroFilter"/> in 2D frame pixel coordinates.
    /// </summary>
    public Vector2[] SmoothedLandmarks2D { get; set; } = new Vector2[21];

    /// <summary>
    /// The 21 hand landmarks smoothed by <see cref="NEXA.Domain.Filter.OneEuroFilter"/> in 3D space (X, Y in pixel space, Z in depth units).
    /// </summary>
    public Vector3[] SmoothedLandmarks3D { get; set; } = new Vector3[21];

    /// <summary>
    /// The recognized pose of the hand.
    /// </summary>
    public HandGesture Gesture { get; set; }

    /// <summary>
    /// The number of this hand. It stays the same as long as the hand is visible.
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// Whether this hand can control the gestures with one hand. The hand tracker selects one hand and keeps it,
    /// so that the control does not jump between both hands.
    /// </summary>
    public bool IsPrimary { get; set; } = true;

    /// <summary>
    /// Handedness classification string ("Right" or "Left") forwarded from <see cref="RawResult"/>.
    /// </summary>
    public string Handedness => RawResult.Handedness;

    /// <summary>
    /// Hand presence detection confidence score (0.0f to 1.0f).
    /// </summary>
    public float Confidence => RawResult.Confidence;

    /// <summary>
    /// The visual bounding box enclosing the hand.
    /// </summary>
    public RectangleF BoundingBox => RawResult.BoundingBox;

    /// <summary>
    /// Gets the estimated 2D pixel coordinate of the palm center (middle knuckle joint index 9).
    /// </summary>
    public Vector2 PalmCenter => SmoothedLandmarks2D.Length > 9 ? SmoothedLandmarks2D[9] : default;

    /// <summary>
    /// Gets the size of the palm in pixels. All gestures use it to compare distances and speeds, so they work the
    /// same at any distance from the camera.
    /// <para>
    /// A tilted palm looks shorter or narrower, so the larger of its length and 1.3 times its width counts. In the
    /// HaGRIDv2 dataset, the palm of a flat hand that faces the camera is about 1.4 times as long as wide.
    /// </para>
    /// </summary>
    public double PalmSize => Math.Max(Distance(0, 9), Distance(5, 17) * 1.3);

    /// <summary>
    /// Computes the 2D Euclidean pixel distance between two smoothed landmark joints.
    /// </summary>
    /// <param name="idx1">Index of the first landmark (0 to 20).</param>
    /// <param name="idx2">Index of the second landmark (0 to 20).</param>
    /// <returns>The straight-line distance in pixels: <c>sqrt((x1-x2)^2 + (y1-y2)^2)</c>.</returns>
    public double Distance(int idx1, int idx2)
    {
        return Vector2.Distance(SmoothedLandmarks2D[idx1], SmoothedLandmarks2D[idx2]);
    }
}
