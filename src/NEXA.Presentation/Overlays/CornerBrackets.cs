using OpenCvSharp;

namespace NEXA.Presentation.Overlays;

/// <summary>
/// Draws a frame that only consists of its four corners.
/// </summary>
internal static class CornerBrackets
{
    /// <summary>
    /// Draws one horizontal and one vertical line at each corner.
    /// </summary>
    /// <param name="frame">The image to draw on.</param>
    /// <param name="left">Left edge of the frame.</param>
    /// <param name="top">Top edge of the frame.</param>
    /// <param name="width">Width of the frame.</param>
    /// <param name="height">Height of the frame.</param>
    /// <param name="length">Length of each line.</param>
    /// <param name="color">Color of the lines.</param>
    public static void Draw(Mat frame, int left, int top, int width, int height, int length, Scalar color)
    {
        int right = left + width;
        int bottom = top + height;

        DrawCorner(frame, left, top, length, length, color);
        DrawCorner(frame, right, top, -length, length, color);
        DrawCorner(frame, left, bottom, length, -length, color);
        DrawCorner(frame, right, bottom, -length, -length, color);
    }

    private static void DrawCorner(Mat frame, int x, int y, int horizontalLength, int verticalLength, Scalar color)
    {
        Cv2.Line(frame, new Point(x, y), new Point(x + horizontalLength, y), color, 2);
        Cv2.Line(frame, new Point(x, y), new Point(x, y + verticalLength), color, 2);
    }
}
