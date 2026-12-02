using System;
using NEXA.Infrastructure.Adapters.Display;
using NEXA.Presentation.Overlays;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Presentation.Overlays;

/// <summary>
/// Tests how the shapes for the desktop are drawn, and that the window on the desktop lets clicks through.
/// </summary>
public class DesktopShapeRendererTests
{
    private static readonly Scalar Color = new(255, 200, 40);

    [Fact]
    public void TheBounds_ContainAllShapes_WithAMargin()
    {
        Rect bounds = DesktopShapeRenderer.GetBounds([new DesktopDot(100, 100, 10, Color), new DesktopRing(300, 200, 20, 1f, Color)]);

        Assert.Equal(new Rect(82, 82, 246, 146), bounds);
        Assert.Equal(default, DesktopShapeRenderer.GetBounds([]));
    }

    [Theory]
    [InlineData(true, 100, 260)]
    [InlineData(false, -60, 100)]
    public void AnArrow_PointsInItsDirection(bool toTheRight, int left, int right)
    {
        Rect bounds = DesktopShapeRenderer.GetBounds([new DesktopArrow(100, 50, 160, toTheRight, Color)]);

        Assert.Equal((left - 8, right + 8), (bounds.Left, bounds.Right));
    }

    // Windows needs colors that are already multiplied with the opacity, also at the soft edges
    [Fact]
    public void ThePixels_AreMultipliedWithTheOpacity()
    {
        DesktopShape[] shapes = [new DesktopRing(50, 50, 30, 0.75f, Color), new DesktopLabel(60, 120, "CLICK", 0.6, Color)];
        Rect bounds = DesktopShapeRenderer.GetBounds(shapes);

        using Mat image = DesktopShapeRenderer.Render(shapes, bounds);

        Assert.Equal(MatType.CV_8UC4, image.Type());
        Assert.Equal((bounds.Width, bounds.Height), (image.Width, image.Height));
        int soft = 0;
        int height = image.Height;
        int width = image.Width;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Vec4b pixel = image.At<Vec4b>(y, x);
                Assert.True(pixel.Item0 <= pixel.Item3 && pixel.Item1 <= pixel.Item3 && pixel.Item2 <= pixel.Item3, $"{x}/{y}");
                soft += pixel.Item3 is > 0 and < 255 ? 1 : 0;
            }
        }

        Assert.True(soft > 50); // The edges are smooth
        Assert.Equal(new Vec4b(0, 0, 0, 0), image.At<Vec4b>(0, 0)); // The corner is transparent
    }

    [Fact]
    public void ADot_HasItsColorInTheMiddle_AndARingIsEmptyInside()
    {
        using Mat dot = DesktopShapeRenderer.Render([new DesktopDot(20, 20, 10, Color)], new Rect(0, 0, 40, 40));
        using Mat ring = DesktopShapeRenderer.Render([new DesktopRing(20, 20, 15, 1f, Color)], new Rect(0, 0, 40, 40));

        Assert.Equal(new Vec4b(255, 200, 40, 255), dot.At<Vec4b>(20, 20));
        Assert.Equal(new Vec4b(0, 0, 0, 0), ring.At<Vec4b>(20, 20));
        Assert.Equal(255, ring.At<Vec4b>(5, 20).Item3); // The top of the ring
    }

    [Fact]
    public void APartialRing_StartsAtTheTop()
    {
        using Mat ring = DesktopShapeRenderer.Render([new DesktopRing(20, 20, 15, 0.25f, Color)], new Rect(0, 0, 40, 40));

        Assert.Equal(255, ring.At<Vec4b>(20, 35).Item3); // A quarter reaches the right side
        Assert.Equal(0, ring.At<Vec4b>(35, 20).Item3); // ... but not the bottom
    }

    [Fact]
    public void ALabel_HasADarkBackground()
    {
        DesktopLabel label = new(100, 30, "DRAG", 0.6, Color);
        Rect bounds = DesktopShapeRenderer.GetBounds([label]);

        using Mat image = DesktopShapeRenderer.Render([label], bounds);

        // The background is 20/20/24 with an opacity of 200, so its colors are multiplied with 200/255
        Assert.Equal(new Vec4b(16, 16, 19, 200), image.At<Vec4b>(9, 9));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnArrow_IsDrawnFromItsStart(bool toTheRight)
    {
        DesktopArrow arrow = new(200, 50, 100, toTheRight, Color);
        Rect bounds = DesktopShapeRenderer.GetBounds([arrow]);

        using Mat image = DesktopShapeRenderer.Render([arrow], bounds);

        int sign = toTheRight ? 1 : -1;
        Assert.Equal(255, image.At<Vec4b>(50 - bounds.Y, 200 + sign * 50 - bounds.X).Item3);
        Assert.Equal(255, image.At<Vec4b>(50 - bounds.Y, 200 + sign * 5 - bounds.X).Item3);
    }

    [Fact]
    public void ALine_ConnectsItsPoints()
    {
        DesktopLine line = new([(100, 100), (200, 100), (200, 150)], 5, Color);
        Rect bounds = DesktopShapeRenderer.GetBounds([line]);

        using Mat image = DesktopShapeRenderer.Render([line], bounds);

        Assert.Equal(new Rect(87, 87, 126, 76), bounds);
        Assert.Equal(255, image.At<Vec4b>(100 - bounds.Y, 150 - bounds.X).Item3);
        Assert.Equal(255, image.At<Vec4b>(125 - bounds.Y, 200 - bounds.X).Item3);
        Assert.Equal(0, image.At<Vec4b>(140 - bounds.Y, 120 - bounds.X).Item3);
    }

    [Fact]
    public void ShapesAreDrawnAtTheirScreenPosition()
    {
        using Mat image = DesktopShapeRenderer.Render([new DesktopDot(1020, 520, 5, Color)], new Rect(1000, 500, 40, 40));

        Assert.Equal(255, image.At<Vec4b>(20, 20).Item3);
        Assert.Equal(0, image.At<Vec4b>(5, 5).Item3);
    }

    // Clicks must always reach the program below, and the window must never take the keyboard
    [Fact]
    public void TheWindowOnTheDesktop_LetsClicksThrough_AndNeverBecomesActive()
    {
        int style = Win32DesktopOverlay.ExtendedStyle;

        Assert.Equal(Win32DesktopOverlay.Transparent, style & Win32DesktopOverlay.Transparent);
        Assert.Equal(Win32DesktopOverlay.Layered, style & Win32DesktopOverlay.Layered);
        Assert.Equal(Win32DesktopOverlay.NoActivate, style & Win32DesktopOverlay.NoActivate);
        Assert.Equal(Win32DesktopOverlay.TopMost, style & Win32DesktopOverlay.TopMost);
        Assert.Equal(Win32DesktopOverlay.ToolWindow, style & Win32DesktopOverlay.ToolWindow);
    }

    // The real window would appear on the desktop, so the test only hides it without creating it
    [Fact]
    public void TheRealWindow_IsOnlyCreatedToShowSomething()
    {
        using Win32DesktopOverlay overlay = new();

        overlay.Show(null, 0, 0);
        overlay.Show(new Mat(), 0, 0);

        Assert.False(overlay.HasWindow);
    }
}
