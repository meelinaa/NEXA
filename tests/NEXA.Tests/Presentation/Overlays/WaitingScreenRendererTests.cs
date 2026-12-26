using NEXA.Presentation.Overlays;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Presentation.Overlays;

/// <summary>
/// Unit tests for <see cref="WaitingScreenRenderer"/>.
/// </summary>
public class WaitingScreenRendererTests
{
    [Fact]
    public void TheWaitingScreen_FillsTheWindow_AndNamesTheSource()
    {
        using Mat image = WaitingScreenRenderer.Create("webcam 0");
        using Mat other = WaitingScreenRenderer.Create("webcam 1");

        Assert.Equal(new Size(1280, 720), image.Size());
        Assert.True(Cv2.Norm(image, other) > 0, "The name of the source is not visible.");
    }
}
