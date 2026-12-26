using System;
using System.Collections.Generic;
using Microsoft.Extensions.Time.Testing;
using NEXA.Application.Abstractions;
using NEXA.Application.Gestures;
using NEXA.Application.Profiles;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Gestures.Arbitration;
using NEXA.Domain.Profiles;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Application.Profiles;

/// <summary>
/// Tests how the profiles change the gestures for the program in front.
/// </summary>
public sealed class ProfileTests : IDisposable
{
    private readonly FakeForegroundApp _foreground = new();
    private readonly FakeInputSink _input = new();
    private readonly ProfileSelector _selector;
    private readonly ProfileInputSink _sink;
    private readonly Mat _frame = new(720, 1280, MatType.CV_8UC3);

    public ProfileTests()
    {
        _selector = new ProfileSelector(_foreground,
        [
            new AppProfile("POWERPNT", ["mouse"], new Dictionary<string, KeyCombination>
            {
                [ProfileActions.DesktopLeft] = KeyCombination.Parse("Left"),
                [ProfileActions.DesktopRight] = KeyCombination.Parse("Right")
            }),
            new AppProfile("chrome.exe", [], new Dictionary<string, KeyCombination>
            {
                [ProfileActions.TrackNext] = KeyCombination.Parse("Alt+Right"),
                [ProfileActions.TrackPrevious] = KeyCombination.Parse("Alt+Left"),
                [ProfileActions.ZoomIn] = KeyCombination.Parse("Ctrl+Plus"),
                [ProfileActions.ZoomOut] = KeyCombination.Parse("Ctrl+Minus")
            })
        ]);
        _sink = new ProfileInputSink(_input, _selector);
    }

    public void Dispose()
    {
        _frame.Dispose();
    }

    [Theory]
    [InlineData("POWERPNT", "POWERPNT")]
    [InlineData("powerpnt.exe", "POWERPNT")]
    [InlineData("Chrome", "chrome")]
    [InlineData("notepad", "")]
    [InlineData(null, "")]
    public void TheProgramInFront_ChoosesTheProfile(string? app, string expected)
    {
        _foreground.ProcessName = app;

        _selector.Update(isIdle: true);

        Assert.Equal(expected, _selector.Current.App);
    }

    // A gesture that started in one program ends with the profile of that program
    [Fact]
    public void DuringAGesture_TheProfileStays()
    {
        _foreground.ProcessName = "POWERPNT";
        Assert.True(_selector.Update(isIdle: true));
        Assert.False(_selector.Update(isIdle: true));

        _foreground.ProcessName = "chrome";
        Assert.False(_selector.Update(isIdle: false));
        Assert.Equal("POWERPNT", _selector.Current.App);

        Assert.True(_selector.Update(isIdle: true));
        Assert.Equal("chrome", _selector.Current.App);
    }

    [Fact]
    public void TwoProfilesForTheSameProgram_AreRejected()
    {
        ArgumentException error = Assert.Throws<ArgumentException>(() => new ProfileSelector(_foreground,
        [
            new AppProfile("chrome", [], new Dictionary<string, KeyCombination>()),
            new AppProfile("Chrome.exe", [], new Dictionary<string, KeyCombination>())
        ]));

        Assert.Contains("two profiles for chrome", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void InAPresentation_ASwipeChangesTheSlide()
    {
        Use("POWERPNT");

        _sink.SwitchDesktop(toTheRight: true);
        _sink.SwitchDesktop(toTheRight: false);
        _sink.SkipTrack(forward: true);

        Assert.Equal([KeyCombination.Parse("Right"), KeyCombination.Parse("Left")], _input.SentKeys);
        Assert.Empty(_input.DesktopSwitches);
        Assert.Equal([true], _input.TrackSkips); // Not replaced in this profile
    }

    [Fact]
    public void InTheBrowser_TheThumbGoesBackAndTheZoomUsesKeys()
    {
        Use("chrome");

        _sink.SkipTrack(forward: false);
        _sink.Zoom(2);
        _sink.Zoom(-1);
        _sink.Zoom(0);
        _sink.SwitchDesktop(toTheRight: true);

        Assert.Equal(
            [KeyCombination.Parse("Alt+Left"), KeyCombination.Parse("Ctrl+Plus"), KeyCombination.Parse("Ctrl+Plus"), KeyCombination.Parse("Ctrl+Minus")],
            _input.SentKeys);
        Assert.Equal([0], _input.ZoomSteps);
        Assert.Equal([true], _input.DesktopSwitches);
    }

    [Fact]
    public void WithoutAProfile_EverythingWorksAsBefore()
    {
        Use("notepad");

        _sink.SwitchDesktop(toTheRight: true);
        _sink.SkipTrack(forward: true);
        _sink.Zoom(1);
        _sink.MoveCursor(10, 20);
        _sink.Click();
        _sink.Scroll(120);
        _sink.LockWorkstation();
        _sink.SendMediaPlayPause();
        _sink.SendUndo();
        _sink.SendRedo();
        _sink.PressLeftButton();
        _sink.ReleaseLeftButton();
        _sink.RightClick();
        _sink.SendKeys(KeyCombination.Parse("F5"));
        _sink.LastFocusedWindow = new WindowId(7);
        _sink.LastFocusedTitle = "Notes";

        Assert.Equal([true], _input.DesktopSwitches);
        Assert.Equal([true], _input.TrackSkips);
        Assert.Equal([1], _input.ZoomSteps);
        Assert.Equal((10, 20, 1, 120), (_input.CursorX, _input.CursorY, _input.ClickCount, _input.TotalScrollDelta));
        Assert.True(_input.IsWorkstationLocked);
        Assert.Equal((1, 1, 1), (_input.MediaPlayPauseCount, _input.UndoCount, _input.RedoCount));
        Assert.Equal((1, 1, 1), (_input.PressCount, _input.ReleaseCount, _input.RightClickCount));
        Assert.Equal([KeyCombination.Parse("F5")], _input.SentKeys);
        Assert.Equal((new WindowId(7), "Notes"), (_input.LastFocusedWindow, _input.LastFocusedTitle));
        Assert.Equal(_input.LastFocusedWindow, _sink.LastFocusedWindow);
        Assert.Equal("Notes", _sink.LastFocusedTitle);
        Assert.Equal(_input.GetMonitors(), _sink.GetMonitors());
    }

    // The coordinator switches gestures off while their program is in front
    [Fact]
    public void AGestureThatIsOffInAProgram_DoesNotRun()
    {
        StubGesture mouse = new("Mouse");
        StubGesture zoom = new("PinchZoom");
        FakeTimeProvider time = new();
        GestureCoordinator coordinator = new([mouse, zoom], new GestureArbitrator(), new EmergencyStop(), time, profiles: _selector);

        _foreground.ProcessName = "POWERPNT";
        time.Advance(TimeSpan.FromMilliseconds(30));
        coordinator.Process(new FrameContext(_frame, [], null));
        Assert.Equal((0, 1), (mouse.Processed, zoom.Processed));
        Assert.Equal(1, mouse.Suspended);

        _foreground.ProcessName = "notepad";
        time.Advance(TimeSpan.FromMilliseconds(30));
        coordinator.Process(new FrameContext(_frame, [], null));
        Assert.Equal((1, 2), (mouse.Processed, zoom.Processed));
    }

    private void Use(string app)
    {
        _foreground.ProcessName = app;
        _selector.Update(isIdle: true);
    }

    private sealed class FakeForegroundApp : IForegroundApp
    {
        public string? ProcessName { get; set; }
    }

    private sealed class StubGesture(string name) : IGestureController
    {
        public string Name { get; } = name;

        public bool Enabled { get; set; } = true;

        public GesturePriority Priority => GesturePriority.OneHand;

        public bool IsEngaged => false;

        public int Processed { get; private set; }

        public int Suspended { get; private set; }

        public void Process(FrameContext context)
        {
            Processed++;
        }

        public void Render(FrameContext context)
        {
        }

        public void Suspend()
        {
            Suspended++;
        }
    }
}
