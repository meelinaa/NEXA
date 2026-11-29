using System.Collections.Generic;
using NEXA.Domain.Tracking.Detection;
using NEXA.Infrastructure.Vision.Detection;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Infrastructure.Vision;

/// <summary>
/// Unit tests for <see cref="PalmBoxDecoder"/>, which converts the model output into positions in the camera image.
/// </summary>
public class PalmBoxDecoderTests
{
    private const int ValuesPerAnchor = 18;
    private const int InputSize = 192;

    // A 1280×720 image is scaled to 192×192. The missing height is filled with bars of 280 pixels each.
    private const float Scale = 1280f;
    private const float BarHeight = 280f;

    [Fact]
    public void Decode_ConvertsBoxAndKeypointsToImagePositions()
    {
        float[] box = CreateBox(width: 19.2f, height: 38.4f);
        SetKeypoint(box, 0, 19.2f, -19.2f);
        SetKeypoint(box, 6, -9.6f, 9.6f);

        PalmDetectionResult palm = Assert.Single(Decode([[0.25f, 0.5f]], [2f], box));

        Assert.Equal(0.881f, palm.Score, 3);
        AssertEqual(new Rect2f(256, 232, 128, 256), palm.Box);
        AssertEqual(new Point2f(448, 232), palm.Keypoints[0]);
        AssertEqual(new Point2f(256, 424), palm.Keypoints[6]);
    }

    [Fact]
    public void Decode_IgnoresUncertainDetections()
    {
        Assert.Empty(Decode([[0.25f, 0.5f]], [-1f], CreateBox(19.2f, 19.2f)));
    }

    [Fact]
    public void Decode_KeepsOnlyTheBestOfOverlappingBoxes()
    {
        float[] boxes = [.. CreateBox(40f, 40f), .. CreateBox(40f, 40f), .. CreateBox(40f, 40f)];

        List<PalmDetectionResult> palms = Decode([[0.25f, 0.5f], [0.26f, 0.5f], [0.75f, 0.5f]], [1f, 3f, 2f], boxes);

        Assert.Equal(2, palms.Count);
        Assert.Equal([0.953f, 0.881f], palms.ConvertAll(palm => float.Round(palm.Score, 3)));
    }

    private static List<PalmDetectionResult> Decode(float[][] anchors, float[] scores, float[] boxes)
    {
        return PalmBoxDecoder.Decode(boxes, scores, anchors, 0.5f, 0.3f, Scale, 0f, BarHeight, InputSize, InputSize);
    }

    private static float[] CreateBox(float width, float height)
    {
        float[] values = new float[ValuesPerAnchor];
        values[2] = width;
        values[3] = height;
        return values;
    }

    private static void SetKeypoint(float[] values, int index, float x, float y)
    {
        values[4 + index * 2] = x;
        values[5 + index * 2] = y;
    }

    private static void AssertEqual(Point2f expected, Point2f actual)
    {
        Assert.Equal(expected.X, actual.X, 2);
        Assert.Equal(expected.Y, actual.Y, 2);
    }

    private static void AssertEqual(Rect2f expected, Rect2f actual)
    {
        Assert.Equal(expected.X, actual.X, 2);
        Assert.Equal(expected.Y, actual.Y, 2);
        Assert.Equal(expected.Width, actual.Width, 2);
        Assert.Equal(expected.Height, actual.Height, 2);
    }
}
