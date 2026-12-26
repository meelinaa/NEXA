using System;
using System.Drawing;
using System.Numerics;

namespace NEXA.Domain.Tracking.Face;

/// <summary>
/// Domain data transfer model representing a detected human face with all 468 MediaPipe facial landmark contour points, spatial bounding box, mouth region, and ear targets.
/// <para>
/// <b>What it is:</b> The 468-point facial telemetry model powering MediaPipe FaceMesh tracking, the "Shhh" microphone mute gesture, and the "Hear-No-Evil" speaker sound mute gesture.
/// </para>
/// </summary>
public class TrackedFace
{
    /// <summary>
    /// The 2D bounding box surrounding the face in camera pixel coordinates.
    /// </summary>
    public RectangleF BoundingBox { get; set; }

    /// <summary>
    /// All 468 discrete 2D facial landmark contour coordinates in camera pixel space.
    /// </summary>
    public Vector2[] Landmarks { get; set; } = new Vector2[468];

    /// <summary>
    /// The exact center point of the mouth lips in camera pixel coordinates.
    /// </summary>
    public Vector2 MouthCenter { get; set; }

    /// <summary>
    /// Proximity radius around the mouth center for the "Shhh" gesture.
    /// </summary>
    public float MouthRadius { get; set; }

    /// <summary>
    /// Estimated position of the left ear tragion / side of head (Landmark 454).
    /// </summary>
    public Vector2 LeftEar { get; set; }

    /// <summary>
    /// Estimated position of the right ear tragion / side of head (Landmark 234).
    /// </summary>
    public Vector2 RightEar { get; set; }

    /// <summary>
    /// Proximity radius around each ear for the "Hear No Evil" gesture.
    /// </summary>
    public float EarRadius { get; set; }

    /// <summary>
    /// Detection confidence score [0.0 to 1.0].
    /// </summary>
    public float Confidence { get; set; } = 1.0f;
}
