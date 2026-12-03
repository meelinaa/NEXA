using System;
using System.Collections.Generic;
using System.Linq;
using NEXA.Application.Abstractions;
using NEXA.Engine;
using NEXA.Presentation.Gestures.Calibration;
using NEXA.Presentation.Gestures.Obs;
using NEXA.Presentation.Gestures.SmartHome;
using NEXA.Presentation.Gestures.Zoom;
using NEXA.Presentation.Overlays;
using NEXA.Tests.Fakes;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Host.Engine;

/// <summary>
/// Tests the functions that are switched with a key: only the basics at the first start, and every change is
/// remembered for the next start.
/// </summary>
public sealed class FunctionSwitchesTests : IDisposable
{
    private readonly GestureSimulator _simulator = new();
    private readonly MemoryFunctionSwitchStore _store = new();
    private readonly FunctionSwitches _switches;

    public FunctionSwitchesTests()
    {
        _switches = Create(_simulator, _store);
    }

    public void Dispose()
    {
        _simulator.Dispose();
    }

    [Fact]
    public void AtTheFirstStart_OnlyTheBasicsAreOn()
    {
        _switches.ApplySaved();

        Assert.Equal(["Mouse", "PinchClicks", "Scroll", "WindowGrab", "Volume", "Plugins", "Custom"],
            _switches.All.Where(function => function.IsOn()).Select(function => function.Id));
        Assert.False(_simulator.Controllers.TwoHand.Enabled);
        Assert.False(_simulator.Controllers.Lock.Enabled);
        Assert.Equal(0, _store.SaveCount);
    }

    [Fact]
    public void EveryChange_IsThereAgainAtTheNextStart()
    {
        _switches.ApplySaved();

        Assert.True(_switches.Toggle('z')); // Zoom on
        Assert.True(_switches.Toggle('W')); // Scrolling off

        using GestureSimulator next = new();
        Create(next, _store).ApplySaved();
        Assert.True(next.Controllers.ExtraGestures.OfType<PinchZoomController>().Single().Enabled);
        Assert.False(next.Controllers.Scroll.Enabled);
        Assert.True(next.Controllers.Mouse.Enabled);
        Assert.False(next.Controllers.TwoHand.Enabled);
    }

    // The lamp blocks the other gestures while its mode is on. Without a server, it would do that for nothing.
    [Fact]
    public void ALampThatIsNotSetUp_StaysOff()
    {
        _switches.ApplySaved();
        SmartHomeController lamp = _simulator.Controllers.ExtraGestures.OfType<SmartHomeController>().Single();

        Assert.True(_switches.Toggle('7'));
        Assert.True(_switches.Toggle('8'));

        Assert.False(lamp.Enabled);
        Assert.False(_simulator.Controllers.ExtraGestures.OfType<ObsController>().Single().Enabled);
        Assert.Equal(0, _store.SaveCount);
        Assert.Contains(_switches.GetOverview(), entry => entry.Key == '7' && !entry.IsAvailable && !entry.IsOn);
        Assert.Equal("Smart home (7): not set up (see the README)", lamp.GetStatusText());
    }

    // A saved switch does not switch on a function that is no longer set up, and unknown names do not disturb
    [Fact]
    public void ASavedSwitch_OnlyAppliesIfTheFunctionCanBeSwitchedOn()
    {
        _store.Save(new Dictionary<string, bool> { ["SmartHome"] = true, ["Removed"] = true, ["Volume"] = false });

        _switches.ApplySaved();

        Assert.False(_simulator.Controllers.ExtraGestures.OfType<SmartHomeController>().Single().Enabled);
        Assert.False(_simulator.Controllers.Volume.Enabled);
        Assert.True(_simulator.Controllers.Mouse.Enabled);

        // The lamp stays saved, so it is on again once its server is set up
        Assert.True(_switches.Toggle('w'));
        Assert.True(_store.Load()["SmartHome"]);
    }

    // The practice switches gestures on for a moment. That must not be saved as a choice of the user.
    [Fact]
    public void OnlyTheSwitchesOfTheUser_AreSaved()
    {
        _switches.ApplySaved();
        _simulator.Controllers.ExtraGestures.OfType<PinchZoomController>().Single().Enabled = true;

        Assert.True(_switches.Toggle('w'));

        IReadOnlyDictionary<string, bool> saved = _store.Load();
        Assert.Equal(["Scroll"], saved.Keys);
        Assert.False(saved["Scroll"]);
    }

    // A function that the user never switched is not saved, so it keeps following appsettings.json
    [Fact]
    public void AFunctionThatWasNeverSwitched_StartsAsInTheSettings()
    {
        _switches.ApplySaved();
        Assert.True(_switches.Toggle('v'));

        // At the next start, the feedback on the desktop is on in appsettings.json
        using GestureSimulator next = new();
        DesktopFeedback desktop = CreateDesktop(next);
        desktop.Enabled = true;
        new FunctionSwitches(next.Controllers, _store, desktop).ApplySaved();

        Assert.True(desktop.Enabled);
        Assert.False(next.Controllers.Volume.Enabled);
    }

    // Nobody would find a new gesture without a line in the overview
    [Fact]
    public void EveryGesture_HasASwitchWithItsOwnKey_ExceptTheCalibration()
    {
        char[] keys = [.. _switches.All.Select(function => function.Key)];

        Assert.Equal(24, keys.Length);
        Assert.Equal(keys.Length, keys.Distinct().Count());
        Assert.All(_simulator.Controllers.ExtraGestures.Where(gesture => gesture is not CalibrationController),
            gesture => Assert.Contains(gesture.Key, keys));
        Assert.All(keys, key => Assert.DoesNotContain(key, "0QPHFSJBR246"));
    }

    [Fact]
    public void EveryLineOfTheOverview_FitsIntoItsColumn()
    {
        IReadOnlyList<FunctionOverviewEntry> entries = _switches.GetOverview();

        Assert.All(entries, entry => Assert.True(FunctionOverviewRenderer.Fits(new Size(1280, 720), entries.Count, entry), entry.Title));
    }

    [Theory]
    [InlineData(1280, 720)]
    [InlineData(640, 480)]
    public void TheOverview_CoversTheImage(int width, int height)
    {
        using Mat frame = new(height, width, MatType.CV_8UC3, Scalar.All(200));

        FunctionOverviewRenderer.Render(frame, _switches.GetOverview(), FunctionSwitches.Actions);

        // The panel darkens the image, and the texts are drawn on it
        using Mat inner = new(frame, new Rect(width / 4, height / 4, width / 2, height / 2));
        Assert.InRange(inner.Mean().Val0, 1, 120);
    }

    [Fact]
    public void TheHud_OnlyShowsFunctionsThatAreOn()
    {
        _switches.ApplySaved();

        IHudStatusProvider[] shown = [.. _simulator.Controllers.Where(OverlayRenderer.IsShownInHud)];

        Assert.Contains(_simulator.Controllers.Mouse, shown);
        Assert.DoesNotContain(_simulator.Controllers.TwoHand, shown);
        Assert.Equal(6, shown.Length); // Mouse, scrolling, windows, volume, plugins and own gestures
    }

    // Green means on. A function that is off must not look like one that is on.
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void AFunctionThatIsOn_IsShownInGreen(bool isOn, bool expectGreen)
    {
        using Mat frame = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));

        FunctionOverviewRenderer.Render(frame, [new FunctionOverviewEntry('Z', "Zoom", "Pinch with both hands", isOn, true)], string.Empty);

        using Mat green = new();
        Cv2.InRange(frame, new Scalar(0, 180, 0), new Scalar(140, 255, 140), green);
        Assert.Equal(expectGreen, Cv2.CountNonZero(green) > 20);
    }

    // Without this line, nobody would know that the key 0 exists
    [Fact]
    public void TheHud_SaysHowToSeeAllGestures()
    {
        using Mat without = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));
        using Mat with = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));
        HudRenderer hud = new();

        hud.Render(without, 30, 1, true, [_simulator.Controllers.Mouse]);
        hud.Render(with, 30, 1, true, [_simulator.Controllers.Mouse], hint: OverlayRenderer.OverviewHint);

        Assert.True(Cv2.Norm(without, with) > 0);
        Assert.Equal("Press 0 for all gestures", OverlayRenderer.OverviewHint);
    }

    private static FunctionSwitches Create(GestureSimulator simulator, IFunctionSwitchStore store)
    {
        return new FunctionSwitches(simulator.Controllers, store, CreateDesktop(simulator));
    }

    private static DesktopFeedback CreateDesktop(GestureSimulator simulator)
    {
        return new DesktopFeedback(new FakeDesktopOverlay(), simulator.Controllers, simulator.EmergencyStop, simulator.Input);
    }
}
