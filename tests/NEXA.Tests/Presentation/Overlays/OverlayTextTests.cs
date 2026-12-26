using NEXA.Presentation.Overlays;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Presentation.Overlays;

/// <summary>
/// Unit tests for <see cref="OverlayText"/>.
/// </summary>
public class OverlayTextTests
{
    // OpenCV causes an error for some of these characters. Which ones depends on the region of Windows.
    [Theory]
    [InlineData("1\u066B5", "1?5")] // The decimal separator of Persian and Arabic regions
    [InlineData("\u22121.5", "-1.5")] // The minus sign of Swedish and Norwegian regions
    [InlineData("Größe 窓", "Groesse ?")]
    public void CharactersThatOpenCvCannotDraw_AreReplaced(string text, string replaced)
    {
        using Mat actual = Draw(text);
        using Mat expected = Draw(replaced);

        Assert.Equal(0, Cv2.Norm(actual, expected));
        Assert.True(Cv2.Norm(actual) > 0);
        Assert.Equal(OverlayText.GetSize(replaced, 0.5), OverlayText.GetSize(text, 0.5));
    }

    private static Mat Draw(string text)
    {
        Mat image = new(60, 300, MatType.CV_8UC3, Scalar.All(0));
        OverlayText.Draw(image, text, new Point(10, 40), 0.5, Scalar.White);
        return image;
    }
}
