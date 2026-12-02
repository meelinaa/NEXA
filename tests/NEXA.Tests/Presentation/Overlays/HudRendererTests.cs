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

    // Each new gesture adds a line. The box must grow, otherwise the last lines would be outside of it.
    [Theory]
    [InlineData(1)]
    [InlineData(11)]
    [InlineData(20)]
    public void TheHud_GrowsWithTheNumberOfLines(int lines)
    {
        using Mat frame = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));
        StatusProvider[] providers = [.. Enumerable.Range(0, lines).Select(i => new StatusProvider($"Line {i}"))];

        new HudRenderer().Render(frame, 30, 1, true, providers);

        Rect area = HudRenderer.GetArea(lines);
        Assert.Equal(new Rect(10, 10, 390, System.Math.Max(256, 66 + (lines - 1) * 18 + 10)), area);
        using Mat below = new(frame, new Rect(0, area.Bottom + 1, 1280, 720 - area.Bottom - 1));
        Assert.Equal(0, Cv2.Norm(below));
        Assert.NotEqual(new Vec3b(0, 0, 0), frame.At<Vec3b>(area.Bottom - 1, 200)); // The frame of the box

        // The last line lies completely inside the box
        using Mat lastLine = new(frame, new Rect(20, 66 + (lines - 1) * 18 - 10, 100, 12));
        Assert.True(Cv2.Norm(lastLine) > 0);
    }

    [Fact]
    public void TheProfile_IsShownInTheFirstLine()
    {
        using Mat withProfile = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));
        using Mat withoutProfile = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));

        new HudRenderer().Render(withProfile, 30, 1, true, [], "POWERPNT");
        new HudRenderer().Render(withoutProfile, 30, 1, true, [], "");

        using Mat lineWith = new(withProfile, new Rect(250, 36, 140, 16));
        using Mat lineWithout = new(withoutProfile, new Rect(250, 36, 140, 16));
        Assert.True(Cv2.Norm(lineWith) > Cv2.Norm(lineWithout));
    }

    private static void AssertAllFit(GestureSimulator simulator)
    {
        string[] texts = simulator.Controllers.StatusProviders.Select(provider => provider.GetStatusText()).ToArray();
        Assert.Equal(19, texts.Length);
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
