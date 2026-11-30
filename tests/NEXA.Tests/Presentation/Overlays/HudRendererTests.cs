using System.Linq;
using NEXA.Application.Abstractions;
using NEXA.Presentation.Overlays;
using NEXA.Tests.Fakes;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Presentation.Overlays;

/// <summary>
/// Unit tests for <see cref="HudRenderer"/>.
/// </summary>
public class HudRendererTests
{
    // Texts that are cut off would be hard to understand
    [Fact]
    public void AllStatusTexts_FitIntoTheHud()
    {
        using GestureSimulator simulator = new(showDemoObject: true);
        AssertAllFit(simulator);

        foreach (IGestureController gesture in simulator.Controllers.Gestures)
        {
            gesture.Enabled = false;
        }

        AssertAllFit(simulator);
    }

    [Theory]
    [InlineData("Screenshot saved, but not copied")]
    [InlineData("Screenshot copied, but saving failed")]
    public void ResultsOfAScreenshot_FitIntoTheHud(string result)
    {
        AssertFits($"Two hands (T): {result}");
    }

    [Fact]
    public void ALongWindowTitle_IsShortened()
    {
        string text = "Window (G): Grabbed [" + new string('W', 500) + "]";

        string result = HudRenderer.Shorten(text);

        Assert.StartsWith("Window (G): Grabbed [WWW", result);
        Assert.EndsWith("W...", result);
        Assert.InRange(HudRenderer.GetWidth(result), HudRenderer.MaxStatusWidth * 0.95, HudRenderer.MaxStatusWidth);
    }

    [Fact]
    public void ALongStatusText_IsNotDrawnOutsideTheHud()
    {
        using Mat frame = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));

        new HudRenderer().Render(frame, 30, 1, true, [new StatusProvider("Window (G): " + new string('W', 500))]);

        using Mat rightOfTheHud = new(frame, new Rect(400, 0, 880, 720));
        Assert.Equal(0, Cv2.Norm(rightOfTheHud));
        Assert.True(Cv2.Norm(frame) > 0);
    }

    private static void AssertAllFit(GestureSimulator simulator)
    {
        string[] texts = simulator.Controllers.StatusProviders.Select(provider => provider.GetStatusText()).ToArray();
        Assert.Equal(11, texts.Length);
        Assert.All(texts, AssertFits);
    }

    private static void AssertFits(string text)
    {
        Assert.Equal(text, HudRenderer.Shorten(text));
    }

    private sealed class StatusProvider(string text) : IHudStatusProvider
    {
        public string GetStatusText()
        {
            return text;
        }

        public Scalar GetStatusColor()
        {
            return Scalar.White;
        }
    }
}
