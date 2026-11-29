using System;
using System.Numerics;
using OpenCvSharp;

namespace NEXA.Tests.Fakes;

/// <summary>
/// Draws a simple face that the real models recognize. The tests therefore do not need a photo of a person.
/// </summary>
public static class DrawnFace
{
    private static readonly Scalar Skin = new(150, 180, 225);
    private static readonly Scalar Shadow = new(120, 150, 200);
    private static readonly Scalar Dark = new(30, 35, 45);
    private static readonly Scalar Lips = new(95, 95, 190);

    /// <summary>The center of the drawn mouth.</summary>
    public static readonly Vector2 Mouth = new(640, 432);

    /// <summary>The horizontal positions of the drawn ears, seen from the camera.</summary>
    public static readonly (float Left, float Right) Ears = (528, 752);

    /// <summary>
    /// Draws the face in the middle of a gray image with 1280 x 720 pixels.
    /// </summary>
    /// <returns>The new image.</returns>
    public static Mat Create()
    {
        Mat image = new(720, 1280, MatType.CV_8UC3, Scalar.All(120));

        FillEllipse(image, 0, 190, 60, 90, Shadow);  // Neck
        FillEllipse(image, 0, -45, 128, 140, Dark);  // Hair
        FillEllipse(image, -112, 5, 16, 30, Shadow); // Ears
        FillEllipse(image, 112, 5, 16, 30, Shadow);
        FillEllipse(image, 0, 15, 108, 145, Skin);   // Head

        foreach (int side in new[] { -1, 1 })
        {
            FillEllipse(image, side * 43, -15, 24, 12, Scalar.All(245)); // Eye
            FillEllipse(image, side * 43, -15, 11, 11, Dark);            // Pupil
            FillEllipse(image, side * 9, 50, 4, 4, Shadow);              // Nostril
            Cv2.Ellipse(image, At(side * 43, -42), new Size(30, 9), side * 4, 180, 360, Dark, 7); // Eyebrow
        }

        Cv2.Line(image, At(-4, -5), At(-13, 42), Shadow, 5); // Nose
        Cv2.Ellipse(image, At(0, 52), new Size(20, 8), 0, 0, 180, Shadow, 4);
        FillEllipse(image, 0, 92, 38, 12, Lips); // Mouth
        Cv2.Line(image, At(-36, 92), At(36, 92), new Scalar(60, 55, 120), 3);

        Cv2.GaussianBlur(image, image, new Size(9, 9), 0); // Soft edges like in a camera image
        return image;
    }

    private static Point At(int x, int y)
    {
        return new Point(640 + x, 340 + y);
    }

    private static void FillEllipse(Mat image, int x, int y, int width, int height, Scalar color)
    {
        Cv2.Ellipse(image, At(x, y), new Size(width, height), 0, 0, 360, color, -1);
    }
}
