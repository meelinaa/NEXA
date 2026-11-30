using System.Linq;
using NEXA.Infrastructure.Vision.Detection;
using Xunit;

namespace NEXA.Tests.Infrastructure.Vision;

/// <summary>
/// Unit tests for <see cref="PalmAnchorGenerator"/>. Its points must be in the same order as the results of the palm model.
/// </summary>
public class PalmAnchorGeneratorTests
{
    private readonly (float X, float Y)[] _anchors =
        [.. PalmAnchorGenerator.GenerateAnchors().Select(anchor => (anchor[0], anchor[1]))];

    // The model input has 192 x 192 pixels. The first 24 x 24 cells have 8 pixels each, the last 12 x 12 have 16.
    [Fact]
    public void EveryCell_HasItsAnchorsInTheMiddle()
    {
        Assert.Equal(2016, _anchors.Length);
        Assert.Equal(CreateGrid(cells: 24, anchorsPerCell: 2).Concat(CreateGrid(cells: 12, anchorsPerCell: 6)), _anchors);
    }

    [Theory]
    [InlineData(0, 4, 4)]
    [InlineData(1, 4, 4)]
    [InlineData(2, 12, 4)]
    [InlineData(48, 4, 12)]
    [InlineData(1151, 188, 188)]
    [InlineData(1152, 8, 8)]
    [InlineData(1158, 24, 8)]
    [InlineData(2015, 184, 184)]
    public void KnownAnchors_AreAtTheirPosition(int index, float x, float y)
    {
        Assert.Equal(x, _anchors[index].X * 192, 3);
        Assert.Equal(y, _anchors[index].Y * 192, 3);
    }

    private static (float X, float Y)[] CreateGrid(int cells, int anchorsPerCell)
    {
        return
        [
            .. from y in Enumerable.Range(0, cells)
               from x in Enumerable.Range(0, cells)
               from _ in Enumerable.Range(0, anchorsPerCell)
               select ((x + 0.5f) / cells, (y + 0.5f) / cells)
        ];
    }
}
