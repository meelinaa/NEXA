using System;
using System.Linq;
using NEXA.Infrastructure.Vision;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Infrastructure.Vision;

/// <summary>
/// Unit tests for <see cref="MatrixExtensions"/>.
/// </summary>
public class MatrixExtensionsTests
{
    [Fact]
    public void TheValues_AreReadAndWrittenAtTheCorrectPosition()
    {
        using Mat matrix = Cv2.GetRotationMatrix2D(new Point2f(0, 0), angle: 90, scale: 2);

        matrix[0, 2] = 5.5;

        double[] values = [matrix[0, 0], matrix[0, 1], matrix[0, 2], matrix[1, 0], matrix[1, 1], matrix[1, 2]];
        double[] expected = [0, 2, 5.5, -2, 0, 0];
        Assert.All(expected.Zip(values), pair => Assert.Equal(pair.First, pair.Second, tolerance: 1e-12));
        Assert.Equal(5.5, matrix.At<double>(0, 2));
    }

    [Fact]
    public void Images_AreRejected()
    {
        using Mat image = new(10, 10, MatType.CV_8UC3, Scalar.All(90));

        Assert.Throws<ArgumentException>(() => image[0, 0]);
        Assert.Throws<ArgumentException>(() => image[0, 0] = 1);

        Assert.Equal(new Vec3b(90, 90, 90), image.At<Vec3b>(0, 0));
    }

    [Fact]
    public void OtherMatrices_AreRejected()
    {
        using Mat floats = new(2, 3, MatType.CV_32FC1, Scalar.All(1));
        using Mat pairs = new(2, 3, MatType.CV_64FC2, Scalar.All(1));

        Assert.Throws<ArgumentException>(() => floats[0, 0]);
        Assert.Throws<ArgumentException>(() => pairs[0, 0]);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(2, 0)]
    [InlineData(0, -1)]
    [InlineData(0, 3)]
    public void PositionsOutsideTheMatrix_AreRejected(int row, int column)
    {
        using Mat matrix = Cv2.GetRotationMatrix2D(new Point2f(0, 0), angle: 90, scale: 2);

        Assert.Throws<ArgumentOutOfRangeException>(() => matrix[row, column]);
        Assert.Throws<ArgumentOutOfRangeException>(() => matrix[row, column] = 1);
    }
}
