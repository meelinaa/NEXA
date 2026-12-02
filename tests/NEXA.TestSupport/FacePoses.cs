using System.Numerics;
using NEXA.Domain.Tracking.Face;

namespace NEXA.TestSupport;

/// <summary>
/// Creates faces for tests. Only the points that the head and blink control use are set: the nose, the edges of the
/// face, the forehead, the chin and the eyelids.
/// </summary>
public static class FacePoses
{
    /// <summary>
    /// Creates a face.
    /// </summary>
    /// <param name="x">The horizontal middle of the face in pixels.</param>
    /// <param name="y">The vertical middle of the face in pixels.</param>
    /// <param name="turn">How far the nose is turned to the side, in face widths.</param>
    /// <param name="tilt">How far the nose is tilted up or down, in face heights.</param>
    /// <param name="eyes">How far the eyes are open: the height of the eye divided by its width.</param>
    /// <returns>The face.</returns>
    public static TrackedFace Create(float x = 640, float y = 300, float turn = 0, float tilt = 0, float eyes = 0.3f)
    {
        const float Width = 200;
        const float Height = 240;
        TrackedFace face = new() { MouthCenter = new Vector2(x, y + 70), MouthRadius = 30 };
        Vector2[] points = face.Landmarks;

        points[234] = new Vector2(x - Width / 2, y);
        points[454] = new Vector2(x + Width / 2, y);
        points[10] = new Vector2(x, y - Height / 2);
        points[152] = new Vector2(x, y + Height / 2);
        points[1] = new Vector2(x + turn * Width, y + tilt * Height);

        SetEye(points, (159, 145, 133, 33), new Vector2(x - 45, y - 40), -1, eyes);
        SetEye(points, (386, 374, 362, 263), new Vector2(x + 45, y - 40), 1, eyes);
        return face;
    }

    // The eye is 40 pixels wide, so its height is 40 times the openness
    private static void SetEye(Vector2[] points, (int Upper, int Lower, int Inner, int Outer) eye, Vector2 middle, int side, float openness)
    {
        points[eye.Inner] = middle - new Vector2(side * 20, 0);
        points[eye.Outer] = middle + new Vector2(side * 20, 0);
        points[eye.Upper] = middle - new Vector2(0, openness * 20);
        points[eye.Lower] = middle + new Vector2(0, openness * 20);
    }
}
