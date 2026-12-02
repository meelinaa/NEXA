using System;
using System.IO;
using System.Linq;
using System.Numerics;
using NEXA.Application.Configuration;
using NEXA.Domain.Calibration;
using NEXA.Infrastructure.Calibration;
using NEXA.Presentation.Gestures.Calibration;
using NEXA.Startup;
using NEXA.Tests.Fakes;
using NEXA.TestSupport;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Presentation.Gestures;

/// <summary>
/// Tests the calibration together with all other gestures, and how its result is saved and used.
/// </summary>
public sealed class CalibrationControllerTests : IDisposable
{
    private static readonly Vector2[] Corners = [new(200, 150), new(1080, 150), new(1080, 570), new(200, 570)];

    private readonly GestureSimulator _simulator = new();
    private readonly CalibrationController _controller;
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("nexa-calibration-");

    public CalibrationControllerTests()
    {
        _controller = _simulator.Controllers.ExtraGestures.OfType<CalibrationController>().Single();
    }

    public void Dispose()
    {
        _simulator.Dispose();
        _folder.Delete(recursive: true);
    }

    [Fact]
    public void TheCalibration_SavesItsResult_AndTheClickValuesApplyAtOnce()
    {
        _simulator.Controllers.Mouse.DwellState.DwellRadiusPx = 50;
        _simulator.Controllers.Mouse.DwellState.RequiredDwellSeconds = 2.0;
        _controller.Enabled = true;

        foreach (Vector2 corner in Corners)
        {
            _simulator.ShowFor(1.7, HandPoses.CreateAtFingertip(HandPose.Pointing, corner.X, corner.Y));
        }

        CalibrationResult result = Assert.Single(_simulator.Calibration.Saved);
        Assert.False(_controller.Enabled);
        Assert.Equal(result.DwellRadiusPixels, _simulator.Controllers.Mouse.DwellState.DwellRadiusPx);
        Assert.Equal(result.DwellClickMilliseconds / 1000.0, _simulator.Controllers.Mouse.DwellState.RequiredDwellSeconds);
        Assert.StartsWith("Calibration (2): Saved (radius 28 px", _controller.GetStatusText());
    }

    // While calibrating, the resting pointing finger must not click
    [Fact]
    public void WhileCalibrating_NothingIsClicked()
    {
        _controller.Enabled = true;

        _simulator.ShowFor(3, HandPoses.CreateAtFingertip(HandPose.Pointing, 600, 400));

        Assert.Equal(0, _simulator.Input.ClickCount);
        Assert.Equal("Calibration", _simulator.ActiveGesture);
        Assert.Equal("Calibration (2): Point to the top left corner", _controller.GetStatusText());
    }

    [Fact]
    public void TheCameraImage_ShowsTheCornerAndTheInstruction()
    {
        using Mat frame = new(720, 1280, MatType.CV_8UC3, Scalar.All(0));
        _controller.Render(new NEXA.Application.Abstractions.FrameContext(frame, [], null));
        Assert.Equal(0, Cv2.CountNonZero(frame.CvtColor(ColorConversionCodes.BGR2GRAY)));

        _controller.Enabled = true;
        _controller.Render(new NEXA.Application.Abstractions.FrameContext(frame, [], null));

        using Mat corner = new(frame, new Rect(0, 0, 80, 80));
        using Mat middle = new(frame, new Rect(0, 330, 1280, 40));
        Assert.True(Cv2.CountNonZero(corner.CvtColor(ColorConversionCodes.BGR2GRAY)) > 50);
        Assert.True(Cv2.CountNonZero(middle.CvtColor(ColorConversionCodes.BGR2GRAY)) > 500);
    }

    [Fact]
    public void PressingTheKeyAgain_CancelsTheCalibration()
    {
        _controller.Enabled = true;
        _simulator.ShowFor(1.7, HandPoses.CreateAtFingertip(HandPose.Pointing, 200, 150));

        _controller.Enabled = false;

        Assert.Null(_controller.Session.CurrentCorner);
        Assert.Empty(_simulator.Calibration.Saved);
        Assert.Equal("Calibration (2): OFF (press 2)", _controller.GetStatusText());
    }

    [Fact]
    public void TheFile_KeepsTheResultForTheNextStart()
    {
        JsonCalibrationStore store = new(Path.Combine(_folder.FullName, "NEXA", "calibration.json"));
        CalibrationResult result = new(0.2f, 45f, 1200, 0.6, 0.02);

        Assert.Null(store.Load());
        store.Save(result);

        Assert.Equal(result, store.Load());
        Assert.Contains("\"dwellRadiusPixels\": 45", File.ReadAllText(store.FilePath));
    }

    [Fact]
    public void ADamagedFile_IsIgnored()
    {
        string path = Path.Combine(_folder.FullName, "calibration.json");
        File.WriteAllText(path, "{ not json");

        Assert.Null(new JsonCalibrationStore(path).Load());
    }

    [Fact]
    public void TheDefaultFile_IsInTheLocalAppDataOfTheUser()
    {
        string expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NEXA", "calibration.json");

        Assert.Equal(expected, new JsonCalibrationStore().FilePath);
    }

    // A changed file must not make the pointer unusable, so every value is kept within its limits again
    [Fact]
    public void TheSavedValues_ReplaceTheSettings_WithinTheirLimits()
    {
        NexaConfiguration configuration = new();
        FakeCalibrationStore store = new() { Stored = new CalibrationResult(0.9f, 500f, 50, 9.0, 0.5) };

        Assert.True(ConfigurationLoader.ApplyCalibration(configuration, store));

        Assert.Equal(0.30f, configuration.Gestures.ScreenComfortMarginPercent);
        Assert.Equal(80f, configuration.Gestures.DwellRadiusPixels);
        Assert.Equal(850, configuration.Gestures.DwellClickMilliseconds);
        Assert.Equal(1.2, configuration.Filtering.MinCutoffFrequency);

        store.Stored = new CalibrationResult(0.1f, 40f, 1200, 0.6, 0.02);
        ConfigurationLoader.ApplyCalibration(configuration, store);
        Assert.Equal((0.1f, 40f, 1200, 0.6), (configuration.Gestures.ScreenComfortMarginPercent, configuration.Gestures.DwellRadiusPixels,
            configuration.Gestures.DwellClickMilliseconds, configuration.Filtering.MinCutoffFrequency));
    }

    [Fact]
    public void WithoutACalibration_TheSettingsStay()
    {
        NexaConfiguration configuration = new();

        Assert.False(ConfigurationLoader.ApplyCalibration(configuration, new FakeCalibrationStore()));

        Assert.Equal(28f, configuration.Gestures.DwellRadiusPixels);
        Assert.Equal(1.2, configuration.Filtering.MinCutoffFrequency);
    }
}
