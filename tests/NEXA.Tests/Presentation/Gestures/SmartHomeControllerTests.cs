using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using NEXA.Application.Abstractions;
using NEXA.Application.Configuration;
using NEXA.DependencyInjection;
using NEXA.Domain.Gestures.SmartHome;
using NEXA.Infrastructure.Adapters.SmartHome;
using NEXA.Presentation.Gestures.SmartHome;
using NEXA.Startup;
using NEXA.Tests.Fakes;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Tests.Presentation.Gestures;

/// <summary>
/// Tests the smart home mode together with all other gestures.
/// </summary>
public sealed class SmartHomeControllerTests : IDisposable
{
    private readonly GestureSimulator _simulator = new();
    private readonly SmartHomeController _controller;
    private readonly FakeSmartHome _home = new();

    public SmartHomeControllerTests()
    {
        _controller = new SmartHomeController(_home, new LightGestureDetector(_simulator.Time));
    }

    public void Dispose()
    {
        _simulator.Dispose();
    }

    [Fact]
    public void TheMode_IsOffByDefault_AndNeedsASetup()
    {
        SmartHomeController controller = _simulator.Controllers.ExtraGestures.OfType<SmartHomeController>().Single();

        Assert.False(controller.Enabled);
        Assert.False(controller.IsAvailable);
        Assert.Equal("Smart home (7): not set up (see the README)", controller.GetStatusText());

        _controller.Enabled = false;
        Assert.True(_controller.IsAvailable);
        Assert.Equal("Smart home (7): OFF (press 7)", _controller.GetStatusText());
    }

    [Fact]
    public void AnOpenHandSwitchesOn_AndAFistSwitchesOff_OncePerHold()
    {
        _controller.Enabled = true;

        Show(HandPoses.Create(HandPose.Open), 1.5);
        Show(HandPoses.Create(HandPose.Fist), 1.5);
        Show(HandPoses.Create(HandPose.Open), 0.3); // Too short

        Assert.Equal(["on", "off"], _home.Commands);
        Assert.True(_controller.IsEngaged);
    }

    [Fact]
    public void ATurnedL_DimsTheLamp()
    {
        _controller.Enabled = true;

        for (int i = 0; i <= 30; i++)
        {
            Show(HandPoses.Create(HandPose.L, rotation: -i), 0.03);
        }

        Assert.NotEmpty(_home.Commands);
        Assert.All(_home.Commands, command => Assert.StartsWith("dim ", command));

        // Lamps react slowly, so only changes of at least 5 % are sent
        int[] values = [.. _home.Commands.Select(command => int.Parse(command[4..], System.Globalization.CultureInfo.InvariantCulture))];
        Assert.All(values.Zip(values.Skip(1)), pair => Assert.True(pair.First - pair.Second >= 5, $"{pair.First} -> {pair.Second}"));
        Assert.InRange(int.Parse(_home.Commands[^1][4..], System.Globalization.CultureInfo.InvariantCulture), 60, 64); // 30 degrees less are 40 % less, sent in steps of 5 %
    }

    [Fact]
    public void WhenSwitchedOff_NothingIsSent()
    {
        Show(HandPoses.Create(HandPose.Open), 1.5);

        Assert.Empty(_home.Commands);
        Assert.False(_controller.IsEngaged);
    }

    [Fact]
    public void TheStatus_ShowsTheConnection()
    {
        _controller.Enabled = true;
        Assert.Equal("Smart home (7): On, not connected yet", _controller.GetStatusText());

        _home.IsConnected = true;
        Assert.Equal("Smart home (7): On (open hand, fist, turned L)", _controller.GetStatusText());
    }

    [Fact]
    public void WithoutAServer_NoConnectionIsOpened()
    {
        using ServiceProvider provider = new ServiceCollection().AddNexaServices(new NexaConfiguration()).BuildServiceProvider();

        Assert.IsType<NoSmartHome>(provider.GetRequiredService<ISmartHomeSink>());
    }

    [Fact]
    public void WithAServer_TheLampIsReachedWithMqtt()
    {
        NexaConfiguration configuration = new();
        configuration.SmartHome.Host = "127.0.0.1";
        configuration.SmartHome.Port = 1;
        configuration.SmartHome.Enabled = true;

        using ServiceProvider provider = new ServiceCollection().AddNexaServices(configuration).BuildServiceProvider();

        Assert.IsType<MqttLightSink>(provider.GetRequiredService<ISmartHomeSink>());
        Assert.True(provider.GetServices<ISwitchableGesture>().OfType<SmartHomeController>().Single().Enabled);
    }

    [Fact]
    public void ASwitchedOnSmartHome_NeedsAServer()
    {
        string folder = Directory.CreateTempSubdirectory("nexa-home-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "appsettings.json"), """{ "Nexa": { "SmartHome": { "Enabled": true } } }""");

            InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => ConfigurationLoader.Load(folder));

            Assert.Contains("SmartHome:Host", error.Message);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private void Show(NEXA.Domain.Tracking.Hand.TrackedHand hand, double seconds)
    {
        hand.IsPrimary = true;
        for (double elapsed = 0; elapsed < seconds; elapsed += 0.03)
        {
            _simulator.Time.Advance(TimeSpan.FromMilliseconds(30));
            _controller.Process(new FrameContext(new OpenCvSharp.Mat(), [hand], null));
        }
    }

    private sealed class FakeSmartHome : ISmartHomeSink
    {
        public List<string> Commands { get; } = [];

        public bool IsConnected { get; set; }

        public void SetLight(bool switchOn) => Commands.Add(switchOn ? "on" : "off");

        public void SetBrightness(int percent) => Commands.Add($"dim {percent}");
    }
}
