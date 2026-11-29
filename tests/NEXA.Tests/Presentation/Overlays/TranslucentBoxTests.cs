using System;
using NEXA.Presentation.Overlays;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Presentation.Overlays;

/// <summary>
/// Unit tests for <see cref="TranslucentBox"/>.
/// </summary>
public sealed class TranslucentBoxTests
{
    // Before, the whole frame was copied and blended. Every pixel must still look the same.
    [Theory]
    [InlineData(10, 10, 390, 256, 0.7)]
    [InlineData(0, 0, 640, 360, 0.25)]
    [InlineData(630, 350, 1, 1, 0.5)]
    [InlineData(-50, -20, 100, 100, 0.8)] // Partly outside of the image
    [InlineData(600, 300, 500, 500, 0.4)]
    [InlineData(100, 100, 50, 50, 0.0)]
    [InlineData(100, 100, 50, 50, 1.0)]
    public void TheResult_IsTheSameAsWithTheWholeFrame(int x, int y, int width, int height, double opacity)
    {
        Rect area = new(x, y, width, height);
        Scalar color = new(15, 120, 240);
        using Mat frame = CreateFrame();
        using Mat expected = frame.Clone();
        using Mat overlay = frame.Clone();
        Cv2.Rectangle(overlay, area, color, -1);
        Cv2.AddWeighted(overlay, opacity, expected, 1.0 - opacity, 0, expected);

        TranslucentBox.Fill(frame, area, color, opacity);

        Assert.Equal(0.0, Cv2.Norm(frame, expected, NormTypes.INF));
    }

    [Theory]
    [InlineData(700, 100, 50, 50)]
    [InlineData(100, -80, 50, 50)]
    [InlineData(100, 100, 0, 50)]
    public void WithoutAVisibleArea_NothingChanges(int x, int y, int width, int height)
    {
        using Mat frame = CreateFrame();
        using Mat expected = frame.Clone();

        TranslucentBox.Fill(frame, new Rect(x, y, width, height), Scalar.White, 0.5);

        Assert.Equal(0.0, Cv2.Norm(frame, expected, NormTypes.INF));
    }

    private static Mat CreateFrame()
    {
        byte[] pixels = new byte[360 * 640 * 3];
        new Random(1).NextBytes(pixels);
        using Mat frame = Mat.FromPixelData(360, 640, MatType.CV_8UC3, pixels);
        return frame.Clone(); // The copy does not depend on the array
    }
}
