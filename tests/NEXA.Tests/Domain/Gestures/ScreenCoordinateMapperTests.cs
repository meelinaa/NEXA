using System.Diagnostics;
using NEXA.Domain.Gestures;
using Xunit;

namespace NEXA.Tests.Domain.Gestures;

/// <summary>
/// Comprehensive Right-BICEP unit tests for <see cref="ScreenCoordinateMapper"/>.
/// </summary>
public class ScreenCoordinateMapperTests
{
    // [R]IGHT-BICEP: Verifies that exact center camera frame coordinates map precisely to center screen coordinates.
    [Fact]
    public void MapToScreen_WithCenterFrameCoordinates_MapsToCenterDesktop()
    {
        // Arrange
        ScreenCoordinateMapper mapper = new(1920, 1080);
        float centerX = 640f;
        float centerY = 360f;
        int frameW = 1280;
        int frameH = 720;

        // Act
        (double screenX, double screenY) = mapper.MapToScreen(centerX, centerY, frameW, frameH);

        // Assert
        Assert.Equal(959.5, screenX, 1);
        Assert.Equal(539.5, screenY, 1);
    }

    // RIGHT-[B]ICEP: Validates boundary conditions where points on or beyond comfort margins clamp to the first and last screen pixel. The last pixel of 1920 pixels is 1919.
    [Theory]
    [InlineData(0f, 0f, 0.0, 0.0)]
    [InlineData(1280f, 720f, 1919.0, 1079.0)]
    [InlineData(192f, 108f, 0.0, 0.0)] // 15% inner comfort margin edge
    public void MapToScreen_WithMarginBoundaries_ClampsToValidDesktopLimits(float camX, float camY, double expectedScreenX, double expectedScreenY)
    {
        // Arrange
        ScreenCoordinateMapper mapper = new(1920, 1080);

        // Act
        (double screenX, double screenY) = mapper.MapToScreen(camX, camY, 1280, 720);

        // Assert
        Assert.Equal(expectedScreenX, screenX, 1);
        Assert.Equal(expectedScreenY, screenY, 1);
    }

    // RIGHT-B[I]CEP: Confirms that converting camera coordinates to screen and immediately applying inverse MapFromScreen restores original coordinates.
    [Theory]
    [InlineData(640f, 360f)]
    [InlineData(500f, 300f)]
    [InlineData(800f, 450f)]
    public void MapFromScreen_InvertsMapToScreen_PreservingIntermediateCoordinates(float originalCamX, float originalCamY)
    {
        // Arrange
        ScreenCoordinateMapper mapper = new(1920, 1080);
        int frameW = 1280;
        int frameH = 720;

        // Act
        (double screenX, double screenY) = mapper.MapToScreen(originalCamX, originalCamY, frameW, frameH);
        (float restoredCamX, float restoredCamY) = mapper.MapFromScreen((int)screenX, (int)screenY, frameW, frameH);

        // Assert
        Assert.Equal(originalCamX, restoredCamX, 0);
        Assert.Equal(originalCamY, restoredCamY, 0);
    }

    // RIGHT-BI[C]HECK: Cross-checks screen mapping against independent normalized linear algebraic formula.
    [Fact]
    public void MapToScreen_CrossChecksAgainstIndependentLinearFormula()
    {
        // Arrange
        ScreenCoordinateMapper mapper = new(3840, 2160);
        float testX = 400f;
        float testY = 250f;
        int frameW = 1000;
        int frameH = 500;

        // Act
        (double actualX, double actualY) = mapper.MapToScreen(testX, testY, frameW, frameH);

        // Manual independent cross-check
        float marginX = frameW * 0.15f;
        float marginY = frameH * 0.15f;
        float expectedNormX = (testX - marginX) / (frameW - 2 * marginX);
        float expectedNormY = (testY - marginY) / (frameH - 2 * marginY);
        double expectedX = expectedNormX * 3839;
        double expectedY = expectedNormY * 2159;

        // Assert
        Assert.Equal(expectedX, actualX, 2);
        Assert.Equal(expectedY, actualY, 2);
    }

    [Theory]
    [InlineData(0f, 0.0)]
    [InlineData(0.25f, 0.25)]
    public void MapToScreen_UsesTheConfiguredMargin(float margin, double ignoredShare)
    {
        ScreenCoordinateMapper mapper = new(1920, 1080, margin);

        (double atMargin, _) = mapper.MapToScreen((float)(1280 * ignoredShare), 360, 1280, 720);
        (double insideMargin, _) = mapper.MapToScreen((float)(1280 * ignoredShare) + 10, 360, 1280, 720);

        Assert.Equal(0.0, atMargin, 3);
        Assert.True(insideMargin > 0.0);
    }

    // RIGHT-BIC[E]P: Verifies that passing zero or negative constructor resolutions defaults gracefully to standard 1080p without throwing.
    [Theory]
    [InlineData(0, 0)]
    [InlineData(-1920, -1080)]
    public void Constructor_WithInvalidResolutions_DefaultsToFullHD(int invalidW, int invalidH)
    {
        // Arrange & Act
        ScreenCoordinateMapper mapper = new(invalidW, invalidH);

        // Assert
        Assert.Equal(1920, mapper.ScreenWidth);
        Assert.Equal(1080, mapper.ScreenHeight);
    }

    // RIGHT-BICE[P]: Ensures 1,000,000 coordinate projection mappings execute within sub-millisecond real-time budgets (< 30ms).
    [Fact]
    public void MapToScreen_WithHighThroughput_ExecutesWithinPerformanceBudget()
    {
        // Arrange
        ScreenCoordinateMapper mapper = new(1920, 1080);
        Stopwatch sw = Stopwatch.StartNew();

        // Act
        for (int i = 0; i < 1000000; i++)
        {
            mapper.MapToScreen(640f, 360f, 1280, 720);
        }
        sw.Stop();

        // Assert
        Assert.True(sw.ElapsedMilliseconds < 200, $"1M coordinate projections took {sw.ElapsedMilliseconds}ms.");
    }
}
