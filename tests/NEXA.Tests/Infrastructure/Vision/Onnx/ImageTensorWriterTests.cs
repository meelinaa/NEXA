using System;
using NEXA.Infrastructure.Vision.Onnx;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Infrastructure.Vision.Onnx;

/// <summary>
/// Unit tests for <see cref="ImageTensorWriter"/>.
/// </summary>
public class ImageTensorWriterTests
{
    // 2 rows × 2 columns with the values 0 to 11
    private static readonly byte[] Pixels = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11];

    [Fact]
    public void WriteHwc_KeepsThePixelOrder()
    {
        using Mat image = CreateImage();
        float[] tensor = new float[12];

        ImageTensorWriter.WriteHwc(image, tensor);

        Assert.Equal(Scale(0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11), tensor);
    }

    [Fact]
    public void WriteChw_SeparatesTheChannels()
    {
        using Mat image = CreateImage();
        float[] tensor = new float[12];

        ImageTensorWriter.WriteChw(image, tensor);

        Assert.Equal(Scale(0, 3, 6, 9, 1, 4, 7, 10, 2, 5, 8, 11), tensor);
    }

    // A cut-out still uses the memory of the large image, so there are unused bytes between its rows.
    [Fact]
    public void Write_CutOutOfALargerImage_SkipsTheBytesBetweenRows()
    {
        using Mat large = new(6, 7, MatType.CV_8UC3, Scalar.All(200));
        using Mat cutOut = new(large, new Rect(3, 2, 2, 2));
        using Mat image = CreateImage();
        image.CopyTo(cutOut);
        float[] hwc = new float[12];
        float[] chw = new float[12];

        ImageTensorWriter.WriteHwc(cutOut, hwc);
        ImageTensorWriter.WriteChw(cutOut, chw);

        Assert.False(cutOut.IsContinuous());
        Assert.Equal(Scale(0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11), hwc);
        Assert.Equal(Scale(0, 3, 6, 9, 1, 4, 7, 10, 2, 5, 8, 11), chw);
    }

    [Fact]
    public void Write_ScalesValuesToTheRangeFromZeroToOne()
    {
        using Mat image = new(1, 1, MatType.CV_8UC3, new Scalar(0, 51, 255));
        float[] tensor = new float[3];

        ImageTensorWriter.WriteHwc(image, tensor);

        Assert.Equal([0f, 0.2f, 1f], tensor);
    }

    [Theory]
    [InlineData(11)]
    [InlineData(13)]
    public void Write_WithWrongTensorSize_ReportsAnError(int length)
    {
        using Mat image = CreateImage();

        Assert.Throws<ArgumentException>(() => ImageTensorWriter.WriteHwc(image, new float[length]));
        Assert.Throws<ArgumentException>(() => ImageTensorWriter.WriteChw(image, new float[length]));
    }

    [Fact]
    public void Write_WithWrongImageType_ReportsAnError()
    {
        using Mat gray = new(2, 2, MatType.CV_8UC1, Scalar.All(0));

        Assert.Throws<ArgumentException>(() => ImageTensorWriter.WriteHwc(gray, new float[12]));
    }

    private static Mat CreateImage()
    {
        return Mat.FromPixelData(2, 2, MatType.CV_8UC3, Pixels).Clone();
    }

    private static float[] Scale(params int[] values)
    {
        return Array.ConvertAll(values, value => value / 255.0f);
    }
}
