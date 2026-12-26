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
        services.AddSingleton<IDesktopOverlay>(new FakeDesktopOverlay());
        services.AddSingleton<IBrightnessSink>(new FakeBrightnessSink());
        services.AddSingleton<ICalibrationStore>(new FakeCalibrationStore());
        services.AddSingleton<IPracticeStore>(new FakePracticeStore());
        services.AddSingleton<ICustomGestureStore>(new FakeCustomGestureStore());
        services.AddSingleton<IProgramLauncher>(new FakeProgramLauncher());

        // Lamp and OBS can only be switched on once they are set up
        services.AddSingleton<ISmartHomeSink>(new SetUpLamp());
        services.AddSingleton<ISceneSwitcher>(new SetUpScenes());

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
    [InlineData('d', "DesktopSwitch")]
    [InlineData('n', "TrackSkip")]
    [InlineData('z', "PinchZoom")]
    [InlineData('a', "AwayLock")]
    [InlineData('k', "PinchButtons")]
    [InlineData('o', "DesktopFeedback")]
    [InlineData('i', "Presentation")]
    [InlineData('y', "Drawing")]
    [InlineData('1', "Brightness")]
    [InlineData('2', "Calibration")]
    [InlineData('3', "Head")]
    [InlineData('4', "Practice")]
    [InlineData('5', "Custom")]
    [InlineData('7', "SmartHome")]
    [InlineData('8', "Obs")]
    [InlineData('9', "Plugins")]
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
        Assert.Equal(23, gestures.Length);

        foreach (IGestureController gesture in gestures)
        {
            gesture.Enabled = false;
            string status = ((IHudStatusProvider)gesture).GetStatusText();
            Match match = Regex.Match(status, @"\(([A-Z1-9])\): OFF \(press \1\)$");
            Assert.True(match.Success, status);

            Assert.True(Press(match.Groups[1].Value[0]));
            Assert.True(gesture.Enabled, status);
        }
    }

    // A new gesture must not take a key that already has a meaning
    [Fact]
    public void TheNewerGestures_HaveTheirOwnKeys()
    {
        char[] keys = [.. _controllers.ExtraGestures.Select(gesture => gesture.Key)];

        Assert.NotEmpty(keys);
        Assert.Equal(keys.Length, keys.Distinct().Count());
        Assert.All(keys, key => Assert.True(char.IsAsciiLetterUpper(key) || char.IsAsciiDigit(key), $"[{key}]"));
        Assert.All(keys, key => Assert.DoesNotContain(key, "QPCWGTMVLUXEFSJBRH"));
    }

    // They are inserted before scrolling, which accepts almost any open hand
    [Fact]
    public void TheNewerGestures_RunBeforeScrolling_AndShowTheirStatus()
    {
        List<IGestureController> order = [.. _controllers.Gestures];
        int scroll = order.IndexOf(_controllers.Scroll);

        Assert.Equal(order.Count - (_controllers.VirtualObject == null ? 1 : 2), scroll);
        Assert.All(_controllers.ExtraGestures, gesture =>
        {
            Assert.InRange(order.IndexOf(gesture), 0, scroll - 1);
            Assert.Contains(gesture, _controllers.StatusProviders.Cast<object>());
        });
    }

    [Fact]
    public void TheListOfKeys_ContainsEveryFunction_WithItsState()
    {
        using System.IO.StringWriter output = new();

        _handler.PrintControls(output);

        Assert.All(_controllers.ExtraGestures, gesture => Assert.Contains($"[{gesture.Key}]", output.ToString()));
        Assert.Contains("[0]         : Show or hide the overview of all gestures", output.ToString());
        Assert.Contains("Virtual desktops: Swipe three fingers to the side", output.ToString());
        Assert.Contains("[K] ON ", output.ToString());
    }

    [Fact]
    public void TheKey0_ShowsAndHidesTheOverview()
    {
        FunctionSwitches switches = _services.GetRequiredService<FunctionSwitches>();
        Dictionary<string, bool> before = GetStates();

        Assert.True(Press('0'));
        Assert.True(switches.ShowsOverview);
        Assert.True(Press('0'));

        Assert.False(switches.ShowsOverview);
        Assert.Equal(before, GetStates());
    }

    // Each switch is saved at once, so that it is still there after a crash
    [Fact]
    public void ASwitchedFunction_IsRememberedAtOnce()
    {
        MemoryFunctionSwitchStore store = (MemoryFunctionSwitchStore)_services.GetRequiredService<IFunctionSwitchStore>();
        bool zoom = _controllers.ExtraGestures.OfType<NEXA.Presentation.Gestures.Zoom.PinchZoomController>().Single().Enabled;

        Assert.True(Press('z'));
        Assert.True(Press('C'));

        Assert.Equal(2, store.SaveCount);
        Assert.Equal(!zoom, store.Load()["PinchZoom"]);
        Assert.False(store.Load()["Mouse"]);
    }

    [Fact]
    public void TheKey6_RecordsANewOwnGesture()
    {
        NEXA.Presentation.Gestures.Custom.CustomGestureController custom =
            _controllers.ExtraGestures.OfType<NEXA.Presentation.Gestures.Custom.CustomGestureController>().Single();

        Assert.True(Press('6'));

        Assert.True(custom.Detector.IsRecording);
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

    private sealed class SetUpLamp : ISmartHomeSink
    {
        public bool IsConnected => false;

        public void SetLight(bool switchOn)
        {
        }

        public void SetBrightness(int percent)
        {
        }
    }

    private sealed class SetUpScenes : ISceneSwitcher
    {
        public bool IsConnected => false;

        public void ShowScene(string sceneName)
        {
        }
    }

    private Dictionary<string, bool> GetStates()
    {
        Dictionary<string, bool> states = new()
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
            ["EmergencyStop"] = _services.GetRequiredService<EmergencyStop>().IsActive,
            ["PinchButtons"] = _controllers.Mouse.Buttons.Enabled,
            ["DesktopFeedback"] = _services.GetRequiredService<DesktopFeedback>().Enabled,
            ["Practice"] = _services.GetRequiredService<PracticeCoach>().IsActive
        };

        foreach (ISwitchableGesture gesture in _controllers.ExtraGestures)
        {
            states.Add(gesture.Name, gesture.Enabled);
        }

        return states;
    }
}
