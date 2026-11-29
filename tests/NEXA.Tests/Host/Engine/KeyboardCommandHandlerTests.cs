using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using NEXA.Application.Abstractions;
using NEXA.Application.Configuration;
using NEXA.Application.Gestures;
using NEXA.DependencyInjection;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.VirtualObject;
using NEXA.Engine;
using NEXA.Presentation.Overlays;
using NEXA.Startup;
using NEXA.Tests.Fakes;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Tests.Host.Engine;

/// <summary>
/// Unit tests for <see cref="KeyboardCommandHandler"/>.
/// </summary>
public sealed class KeyboardCommandHandlerTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly KeyboardCommandHandler _handler;
    private readonly NexaControllerBundle _controllers;

    public KeyboardCommandHandlerTests()
    {
        ServiceCollection services = new();
        services.AddNexaServices(new NexaConfiguration(), CommandLineOptions.Parse(["--demo"]));
        services.AddSingleton<IInputSink, FakeInputSink>();
        services.AddSingleton<IAudioSink, FakeAudioSink>();
        services.AddSingleton<IScreenshotSink, FakeScreenshotSink>();
        services.AddSingleton<IVisionPipeline>(new FakeVisionPipeline(new()));

        _services = services.BuildServiceProvider();
        _handler = _services.GetRequiredService<KeyboardCommandHandler>();
        _controllers = _services.GetRequiredService<NexaControllerBundle>();
    }

    public void Dispose()
    {
        _services.Dispose();
    }

    // Each key must switch exactly one function, in upper and lower case.
    [Theory]
    [InlineData('c', "Mouse")]
    [InlineData('w', "Scroll")]
    [InlineData('g', "WindowGrab")]
    [InlineData('t', "TwoHand")]
    [InlineData('m', "MonitorThrow")]
    [InlineData('v', "Volume")]
    [InlineData('l', "Lock")]
    [InlineData('u', "CircleUndo")]
    [InlineData('x', "ShhhMute")]
    [InlineData('e', "HearNoEvil")]
    [InlineData('f', "FaceOverlay")]
    [InlineData('s', "Smoothing")]
    [InlineData('j', "Joints")]
    [InlineData('b', "BoundingBox")]
    [InlineData('h', "Hud")]
    [InlineData('p', "EmergencyStop")]
    public void Key_SwitchesOnlyItsFunction(char key, string function)
    {
        Dictionary<string, bool> expected = GetStates();

        expected[function] = !expected[function];
        Assert.True(Press(key));
        Assert.Equal(expected, GetStates());

        expected[function] = !expected[function];
        Assert.True(Press(char.ToUpperInvariant(key)));
        Assert.Equal(expected, GetStates());
    }

    // With the wrong key in the status text, nobody could switch the gesture on again
    [Fact]
    public void AGestureThatIsOff_ShowsTheKeyThatSwitchesItOn()
    {
        // The test object cannot be switched off with a key
        IGestureController[] gestures = _controllers.Gestures.Where(gesture => gesture != _controllers.VirtualObject).ToArray();
        Assert.Equal(10, gestures.Length);

        foreach (IGestureController gesture in gestures)
        {
            gesture.Enabled = false;
            string status = ((IHudStatusProvider)gesture).GetStatusText();
            Match match = Regex.Match(status, @"\(([A-Z])\): OFF \(press \1\)$");
            Assert.True(match.Success, status);

            Assert.True(Press(match.Groups[1].Value[0]));
            Assert.True(gesture.Enabled, status);
        }
    }

    [Theory]
    [InlineData(27)]
    [InlineData('q')]
    [InlineData('Q')]
    public void ExitKeys_CloseTheApp(int key)
    {
        Assert.False(Press(key));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData('1')]
    [InlineData(9999)]
    public void OtherKeys_ChangeNothing(int key)
    {
        Dictionary<string, bool> before = GetStates();

        Assert.True(Press(key));

        Assert.Equal(before, GetStates());
    }

    [Theory]
    [InlineData('r')]
    [InlineData('R')]
    public void R_MovesTheTestObjectBack(char key)
    {
        TestObject target = _controllers.VirtualObject!.TargetObject;
        (target.X, target.Y) = (10, 20);

        Assert.True(Press(key));

        // The object starts near the lower right corner of the frame
        Assert.Equal((1280 - 250, 720 - 200), (target.X, target.Y));
    }

    private bool Press(int key)
    {
        return _handler.ProcessKey(key, 1280, 720);
    }

    private Dictionary<string, bool> GetStates()
    {
        return new Dictionary<string, bool>
        {
            ["Mouse"] = _controllers.Mouse.Enabled,
            ["Scroll"] = _controllers.Scroll.Enabled,
            ["WindowGrab"] = _controllers.WindowGrab.Enabled,
            ["TwoHand"] = _controllers.TwoHand.Enabled,
            ["MonitorThrow"] = _controllers.MonitorThrow.Enabled,
            ["Volume"] = _controllers.Volume.Enabled,
            ["Lock"] = _controllers.Lock.Enabled,
            ["CircleUndo"] = _controllers.CircleUndo.Enabled,
            ["ShhhMute"] = _controllers.ShhhMute.Enabled,
            ["HearNoEvil"] = _controllers.HearNoEvil.Enabled,
            ["FaceOverlay"] = _services.GetRequiredService<FaceMeshRenderer>().IsVisible,
            ["Smoothing"] = _services.GetRequiredService<IVisionPipeline>().SmoothingEnabled,
            ["Joints"] = _services.GetRequiredService<HandMeshRenderer>().ShowJoints,
            ["BoundingBox"] = _services.GetRequiredService<HandMeshRenderer>().ShowBoundingBox,
            ["Hud"] = _services.GetRequiredService<HudRenderer>().IsVisible,
            ["EmergencyStop"] = _services.GetRequiredService<EmergencyStop>().IsActive
        };
    }
}
