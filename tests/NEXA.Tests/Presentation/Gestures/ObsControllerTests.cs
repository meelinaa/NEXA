using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Time.Testing;
using NEXA.Application.Abstractions;
using NEXA.Application.Configuration;
using NEXA.Domain.Gestures.Obs;
using NEXA.Presentation.Gestures.Obs;
using NEXA.Startup;
using NEXA.Tests.Fakes;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Tests.Presentation.Gestures;

/// <summary>
/// Tests the OBS mode: counting the fingers, choosing the scenes and showing the connection.
/// </summary>
public sealed class ObsControllerTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly FakeSwitcher _switcher = new();
    private readonly ObsController _controller;

    public ObsControllerTests()
    {
        _controller = new ObsController(_switcher, new FingerCountDetector(_time), ["Camera", "Screen", "Pause"]);
    }

    [Theory]
    [InlineData(HandPose.Pointing, 1)]
    [InlineData(HandPose.Peace, 2)]
    [InlineData(HandPose.ThreeFingers, 3)]
    [InlineData(HandPose.FourFingers, null)]
    [InlineData(HandPose.Open, null)]
    [InlineData(HandPose.Fist, null)]
    [InlineData(HandPose.L, 1)]
    public void TheFingers_AreCounted(HandPose pose, int? expected)
    {
        Assert.Equal(expected, FingerCountDetector.CountFingers(HandPoses.Create(pose)));
    }

    // The index and the little finger together are no count
    [Fact]
    public void TheLittleFinger_MustBeFolded()
    {
        NEXA.Domain.Tracking.Hand.TrackedHand hand = HandPoses.Create(HandPose.Open);
        System.Numerics.Vector2[] points = hand.SmoothedLandmarks2D;
        points[12] = points[9] + (points[0] - points[9]) * 0.05f;
        points[11] = points[9] + (points[10] - points[9]) * 0.4f;
        points[16] = points[13] + (points[0] - points[13]) * 0.05f;
        points[15] = points[13] + (points[14] - points[13]) * 0.4f;

        Assert.Equal(NEXA.Domain.Tracking.Hand.FingerState.Extended, NEXA.Domain.Tracking.Hand.HandShape.Of(hand).Pinky);
        Assert.Null(FingerCountDetector.CountFingers(hand));
    }

    [Fact]
    public void FingersShownBriefly_ChooseTheScene_OncePerShape()
    {
        _controller.Enabled = true;

        Show(HandPose.Peace, 1.0);
        Show(HandPose.Pointing, 0.2); // Too short
        Show(HandPose.ThreeFingers, 0.5);

        Assert.Equal(["Screen", "Pause"], _switcher.Scenes);
        Assert.Equal("Pause", _controller.LastScene);
        Assert.True(_controller.IsEngaged);
    }

    [Fact]
    public void WithFewerScenes_TheOtherCountsDoNothing()
    {
        ObsController controller = new(_switcher, new FingerCountDetector(_time) { Enabled = true }, ["Only"]);

        Show(controller, HandPose.Peace, 1.0);
        Show(controller, HandPose.Pointing, 1.0);

        Assert.Equal(["Only"], _switcher.Scenes);
    }

    [Fact]
    public void TheMode_IsOffByDefault_AndShowsTheConnection()
    {
        Show(HandPose.Peace, 1.0);
        Assert.Empty(_switcher.Scenes);
        Assert.Equal("OBS (8): OFF (press 8)", _controller.GetStatusText());

        _controller.Enabled = true;
        Assert.Equal("OBS (8): On, not connected", _controller.GetStatusText());
        OpenCvSharp.Scalar lost = _controller.GetStatusColor();

        _switcher.IsConnected = true;
        Assert.Equal("OBS (8): On (1 to 3 fingers)", _controller.GetStatusText());
        Assert.NotEqual(lost, _controller.GetStatusColor());
    }

    [Theory]
    [InlineData("""{ "Nexa": { "Obs": { "Enabled": true } } }""", "Obs:Host")]
    [InlineData("""{ "Nexa": { "Obs": { "Scenes": "a, b, c, d" } } }""", "Obs:Scenes")]
    [InlineData("""{ "Nexa": { "Obs": { "Scenes": " , " } } }""", "Obs:Scenes")]
    public void WrongSettings_AreNamed(string json, string setting)
    {
        string folder = Directory.CreateTempSubdirectory("nexa-obs-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "appsettings.json"), json);

            InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => ConfigurationLoader.Load(folder));

            Assert.Contains(setting, error.Message);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void TheScenes_AreReadFromTheText()
    {
        Assert.Equal(["Scene 1", "Scene 2", "Scene 3"], new ObsOptions().GetScenes());
        Assert.Equal(["A", "B"], new ObsOptions { Scenes = " A ,B, " }.GetScenes());
    }

    private void Show(HandPose pose, double seconds) => Show(_controller, pose, seconds);

    private void Show(ObsController controller, HandPose pose, double seconds)
    {
        NEXA.Domain.Tracking.Hand.TrackedHand hand = HandPoses.Create(pose);
        hand.IsPrimary = true;
        for (double elapsed = 0; elapsed < seconds; elapsed += 0.03)
        {
            _time.Advance(TimeSpan.FromMilliseconds(30));
            controller.Process(new FrameContext(new OpenCvSharp.Mat(), [hand], null));
        }
    }

    private sealed class FakeSwitcher : ISceneSwitcher
    {
        public List<string> Scenes { get; } = [];

        public bool IsConnected { get; set; }

        public void ShowScene(string sceneName) => Scenes.Add(sceneName);
    }
}
