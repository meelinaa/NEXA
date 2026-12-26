using System;
using System.Numerics;
using NEXA.Domain.Tracking.Face;

namespace NEXA.Domain.Gestures.Head;

/// <summary>
/// Reads the direction of the head and how far the eyes are open from the 468 points of the face model.
/// <para>
/// <b>No gaze:</b> The model has no points on the iris, so it cannot tell where the eyes look. Only the head turns
/// the pointer.
/// </para>
/// </summary>
public static class FaceMeasurements
{
    /// <summary>The tip of the nose.</summary>
    public const int NoseTip = 1;

    /// <summary>The middle of the forehead.</summary>
    public const int Forehead = 10;

    /// <summary>The chin.</summary>
    public const int Chin = 152;

    /// <summary>The edge of the face on the right side of the image.</summary>
    public const int RightCheek = 454;

    /// <summary>The edge of the face on the left side of the image.</summary>
    public const int LeftCheek = 234;

    // Upper lid, lower lid, inner corner and outer corner of both eyes
    private static readonly (int Upper, int Lower, int Inner, int Outer) FirstEye = (159, 145, 133, 33);
    private static readonly (int Upper, int Lower, int Inner, int Outer) SecondEye = (386, 374, 362, 263);

    /// <summary>
    /// Returns where the head points: the position of the nose between the edges of the face.
    /// </summary>
    /// <param name="face">The face.</param>
    /// <returns>Sideways and up or down, each about from -0.5 to 0.5. 0/0 looks straight ahead.</returns>
    public static Vector2 GetDirection(TrackedFace face)
    {
        Vector2[] points = face.Landmarks;
        float width = Vector2.Distance(points[LeftCheek], points[RightCheek]);
        float height = Vector2.Distance(points[Forehead], points[Chin]);
        if (width < 1f || height < 1f)
        {
            return Vector2.Zero;
        }

        float x = (points[NoseTip].X - (points[LeftCheek].X + points[RightCheek].X) / 2f) / width;
        float y = (points[NoseTip].Y - (points[Forehead].Y + points[Chin].Y) / 2f) / height;
        return new Vector2(x, y);
    }

    /// <summary>
    /// Returns how far both eyes are open: the height of the eye divided by its width.
    /// </summary>
    /// <param name="face">The face.</param>
    /// <returns>The smaller value of both eyes. Open eyes are about 0.3, closed eyes below 0.15. An eye without
    /// width counts as open, so that a broken result of the model never clicks.</returns>
    public static float GetEyeOpenness(TrackedFace face)
    {
        return Math.Min(GetOpenness(face, FirstEye), GetOpenness(face, SecondEye));
    }

    private static float GetOpenness(TrackedFace face, (int Upper, int Lower, int Inner, int Outer) eye)
    {
        Vector2[] points = face.Landmarks;
        float width = Vector2.Distance(points[eye.Inner], points[eye.Outer]);
        return width < 1f ? float.MaxValue : Vector2.Distance(points[eye.Upper], points[eye.Lower]) / width;
    }
}
