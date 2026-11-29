using NEXA.Presentation.Overlays;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Presentation.Overlays;

/// <summary>
/// Unit tests for <see cref="CornerBrackets"/>.
/// </summary>
public class CornerBracketsTests
{
    [Theory]
    [InlineData(20, 10, 1, 1)]
    [InlineData(180, 10, -1, 1)]
    [InlineData(20, 130, 1, -1)]
    [InlineData(180, 130, -1, -1)]
    public void Draw_AddsAHorizontalAndAVerticalLineToEachCorner(int x, int y, int horizontal, int vertical)
    {
        using Mat frame = new(150, 200, MatType.CV_8UC1, Scalar.All(0));

        CornerBrackets.Draw(frame, 20, 10, 160, 120, length: 25, Scalar.All(255));

        Assert.True(frame.At<byte>(y, x + horizontal * 20) > 0, "The horizontal line is missing.");
        Assert.True(frame.At<byte>(y + vertical * 20, x) > 0, "The vertical line is missing.");
    }

    // The right side of the frame around a hand used to be a solid line.
    [Theory]
    [InlineData(20, 70)]
    [InlineData(180, 70)]
    [InlineData(100, 10)]
    [InlineData(100, 130)]
    public void Draw_LeavesTheMiddleOfEachSideOpen(int x, int y)
    {
        using Mat frame = new(150, 200, MatType.CV_8UC1, Scalar.All(0));

        CornerBrackets.Draw(frame, 20, 10, 160, 120, length: 25, Scalar.All(255));

        Assert.Equal(0, frame.At<byte>(y, x));
    }
}
