using System;
using System.IO;
using System.Linq;
using NEXA.Application.Abstractions;
using NEXA.Application.Configuration;
using NEXA.Domain.Abstractions;
using NEXA.Domain.Calibration;
using NEXA.Domain.Gestures;
using NEXA.Domain.Gestures.Mouse;
using NEXA.Engine;
using NEXA.Presentation.Gestures.AwayLock;
using NEXA.Startup;
using NEXA.Tests.Fakes;
using NEXA.TestSupport;
using Xunit;

namespace NEXA.Tests.Host.Startup;

/// <summary>
/// Tests the settings window and how NEXA takes changed settings over while it runs.
/// </summary>
public sealed class LiveSettingsTests : IDisposable
{
    private readonly GestureSimulator _simulator = new();
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("nexa-live-");
    private readonly FakeCalibrationStore _calibration = new();
    private readonly DesktopFeedback _desktop;
    private readonly LiveSettings _live;

    public LiveSettingsTests()
    {
        _desktop = new DesktopFeedback(new FakeDesktopOverlay(), _simulator.Controllers, _simulator.EmergencyStop, _simulator.Input);
        _live = new LiveSettings(
            _folder.FullName,
            _calibration,
            _simulator.Get<IGestureArbitrator>(),
            _simulator.Get<DwellClickDetector>(),
            _simulator.Get<ScreenCoordinateMapper>(),
            _simulator.Controllers,
            _desktop);
    }

    public void Dispose()
    {
        _live.Dispose();
        _simulator.Dispose();
        _folder.Delete(recursive: true);
    }

    [Fact]
    public void AChangedFile_IsTakenOverAtOnce()
    {
        Write("""{ "Nexa": { "Gestures": { "DwellClickMilliseconds": 1500, "DwellRadiusPixels": 40, "ScreenComfortMarginPercent": 0.2, "LockWhenAway": true } } }""");

        Assert.True(_live.Update());

        DwellClickState dwell = _simulator.Controllers.Mouse.DwellState;
        Assert.Equal((1.5, 40f), (dwell.RequiredDwellSeconds, dwell.DwellRadiusPx));
        Assert.Equal(0.2f, _simulator.Get<ScreenCoordinateMapper>().Margin);
        Assert.True(_simulator.Controllers.ExtraGestures.OfType<AwayLockController>().Single().Enabled);
    }

    // A changed value neither breaks off a gesture in progress nor triggers one
    [Fact]
    public void DuringAGesture_TheChangeWaits()
    {
        _simulator.ShowFor(0.5, HandPoses.Create(HandPose.Pointing, 600));
        Assert.Equal("Mouse", _simulator.ActiveGesture);
        double progress = _simulator.Controllers.Mouse.DwellState.HoverProgress;

        Write("""{ "Nexa": { "Gestures": { "DwellClickMilliseconds": 300 } } }""");
        Assert.False(_live.Update());
        _simulator.ShowFrame(HandPoses.Create(HandPose.Pointing, 600));

        Assert.True(_live.HasChanges);
        Assert.Equal(0, _simulator.Input.ClickCount);
        Assert.True(_simulator.Controllers.Mouse.DwellState.HoverProgress >= progress);

        _simulator.ShowFor(0.5);
        Assert.True(_live.Update());
        Assert.Equal(0.3, _simulator.Controllers.Mouse.DwellState.RequiredDwellSeconds);
    }

    // The same rules as at the start: a file with mistakes changes nothing
    [Fact]
    public void AFileWithMistakes_IsNotTakenOver()
    {
        double before = _simulator.Controllers.Mouse.DwellState.RequiredDwellSeconds;
        Write("""{ "Nexa": { "Gestures": { "DwellClickMilliseconds": 5 } } }""");

        Assert.False(_live.Update());

        Assert.Equal(before, _simulator.Controllers.Mouse.DwellState.RequiredDwellSeconds);
    }

    // The calibration keeps its values also after a change of the file
    [Fact]
    public void TheCalibration_StaysAfterAChange()
    {
        _calibration.Stored = new CalibrationResult(0.1f, 55f, 1300, 0.7, 0.03);
        Write("""{ "Nexa": { "Gestures": { "DwellRadiusPixels": 20 } } }""");

        Assert.True(_live.Update());

        Assert.Equal(55f, _simulator.Controllers.Mouse.DwellState.DwellRadiusPx);
    }

    // A value that was changed later, for example by the calibration, stays until the file changes again.
    // The file is written before the watcher starts, so no late message of the watcher can disturb the test.
    [Fact]
    public void AChange_IsTakenOverOnlyOnce()
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("nexa-live-");
        try
        {
            File.WriteAllText(Path.Combine(folder.FullName, "appsettings.json"), """{ "Nexa": { "Gestures": { "DwellClickMilliseconds": 1500 } } }""");
            using LiveSettings live = new(
                folder.FullName,
                _calibration,
                _simulator.Get<IGestureArbitrator>(),
                _simulator.Get<DwellClickDetector>(),
                _simulator.Get<ScreenCoordinateMapper>(),
                _simulator.Controllers,
                new DesktopFeedback(new FakeDesktopOverlay(), _simulator.Controllers, _simulator.EmergencyStop, _simulator.Input));
            live.NotifyChanged();
            Assert.True(live.Update());

            DwellClickState dwell = _simulator.Controllers.Mouse.DwellState;
            dwell.RequiredDwellSeconds = 1.1;

            Assert.False(live.HasChanges);
            Assert.False(live.Update());
            Assert.Equal(1.1, dwell.RequiredDwellSeconds);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    // A changed switch in the file is remembered for the next start, like a key
    [Fact]
    public void AChangedSwitchInTheFile_IsRemembered()
    {
        MemoryFunctionSwitchStore store = new();
        using LiveSettings live = new(
            _folder.FullName,
            _calibration,
            _simulator.Get<IGestureArbitrator>(),
            _simulator.Get<DwellClickDetector>(),
            _simulator.Get<ScreenCoordinateMapper>(),
            _simulator.Controllers,
            _desktop,
            new FunctionSwitches(_simulator.Controllers, store, _desktop));
        File.WriteAllText(Path.Combine(_folder.FullName, "appsettings.json"), """{ "Nexa": { "Gestures": { "ShowFeedbackOnDesktop": true } } }""");
        live.NotifyChanged();

        Assert.True(live.Update());

        Assert.True(_desktop.Enabled);
        Assert.True(store.Load()["DesktopFeedback"]);
    }

    // Saving another value in the settings window must not undo a switch that was made with a key
    [Fact]
    public void AnotherChangeOfTheFile_DoesNotUndoAKey()
    {
        AwayLockController awayLock = _simulator.Controllers.ExtraGestures.OfType<AwayLockController>().Single();
        awayLock.Enabled = true;

        Write("""{ "Nexa": { "Gestures": { "DwellClickMilliseconds": 1200 } } }""");

        Assert.True(_live.Update());
        Assert.True(awayLock.Enabled);
        Assert.Equal(1.2, _simulator.Controllers.Mouse.DwellState.RequiredDwellSeconds);
    }

    [Fact]
    public void WithoutAChange_NothingIsRead()
    {
        Assert.False(_live.HasChanges);
        Assert.False(_live.Update());
    }

    // The settings window writes into a file that already exists
    [Fact]
    public void TheFileWatcher_NoticesANewAndAChangedFile()
    {
        string file = Path.Combine(_folder.FullName, "appsettings.json");
        File.WriteAllText(file, "{ }");
        Assert.True(WaitForChange());
        Assert.True(_live.Update());

        File.WriteAllText(file, """{ "Nexa": { "Gestures": { "DwellClickMilliseconds": 1200 } } }""");

        Assert.True(WaitForChange());
    }

    [Theory]
    [InlineData(-0.1f, 0f)]
    [InlineData(0.2f, 0.2f)]
    [InlineData(0.9f, 0.45f)]
    public void TheMargin_StaysWithinItsLimits(float margin, float expected)
    {
        ScreenCoordinateMapper mapper = _simulator.Get<ScreenCoordinateMapper>();

        mapper.Margin = margin;

        Assert.Equal(expected, mapper.Margin);
    }

    [Fact]
    public void TheDocument_ChangesValues_AndKeepsTheRest()
    {
        SettingsDocument document = SettingsDocument.Parse("""
            {
              // A comment
              "Logging": { "Level": "Debug" },
              "Nexa": { "Gestures": { "DwellClickMilliseconds": 850, "UseAllMonitors": true } }
            }
            """);

        document.Set("Gestures:DwellClickMilliseconds", 1200);
        document.Set("Gestures:LockWhenAway", true);
        document.Set("Filtering:PredictionMilliseconds", 40);
        document.Set("Gestures:ScreenComfortMarginPercent", 0.123456);

        Assert.Equal("1200", document.Get("Gestures:DwellClickMilliseconds"));
        Assert.Equal("true", document.Get("Gestures:LockWhenAway"));
        Assert.Equal("true", document.Get("Gestures:UseAllMonitors"));
        Assert.Equal("40", document.Get("Filtering:PredictionMilliseconds"));
        Assert.Equal("0.1235", document.Get("Gestures:ScreenComfortMarginPercent"));
        Assert.Null(document.Get("Gestures:Missing"));
        Assert.Contains("\"Level\": \"Debug\"", document.ToString());
        Assert.Empty(document.Validate());
    }

    [Theory]
    [InlineData("Gestures:DwellClickMilliseconds", 50, "DwellClickMilliseconds")]
    [InlineData("Filtering:PredictionMilliseconds", 500, "PredictionMilliseconds")]
    public void TheDocument_IsCheckedWithTheRulesOfTheStart(string path, int value, string setting)
    {
        SettingsDocument document = SettingsDocument.Parse(string.Empty);

        document.Set(path, value);

        Assert.Contains(document.Validate(), error => error.Contains(setting, StringComparison.Ordinal));
    }

    [Fact]
    public void AWrongType_IsAMistakeToo()
    {
        SettingsDocument document = SettingsDocument.Parse("""{ "Nexa": { "Gestures": { "DwellClickMilliseconds": "slow" } } }""");

        Assert.Single(document.Validate());
        Assert.Throws<System.Text.Json.JsonException>(() => SettingsDocument.Parse("[ 1, 2 ]"));
        Assert.Throws<ArgumentException>(() => document.Set("Gestures:Name", 'x'));
    }

    private bool WaitForChange()
    {
        for (int i = 0; i < 250 && !_live.HasChanges; i++)
        {
            System.Threading.Thread.Sleep(20);
        }

        return _live.HasChanges;
    }

    private void Write(string json)
    {
        File.WriteAllText(Path.Combine(_folder.FullName, "appsettings.json"), json);
        _live.NotifyChanged();
    }
}
