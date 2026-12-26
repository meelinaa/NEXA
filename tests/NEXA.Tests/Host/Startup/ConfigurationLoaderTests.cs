using System;
using System.IO;
using System.Text.Json;
using NEXA.Application.Configuration;
using NEXA.Startup;
using Xunit;

namespace NEXA.Tests.Host.Startup;

/// <summary>
/// Unit tests for <see cref="ConfigurationLoader"/>.
/// </summary>
public sealed class ConfigurationLoaderTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("nexa-config-").FullName;

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void Load_WithoutFile_ReturnsDefaults()
    {
        NexaConfiguration configuration = ConfigurationLoader.Load(_directory);

        Assert.Equal(ToJson(new NexaConfiguration()), ToJson(configuration));
    }

    [Fact]
    public void Load_UsesValuesFromFile_AndKeepsOtherDefaults()
    {
        WriteFile("""
            {
              "Nexa": {
                "Camera": { "FrameWidth": 640 },
                "Tracking": { "IntraOpThreads": 4, "AllowThreadSpinning": true },
                "Gestures": { "DwellClickMilliseconds": 1200 }
              }
            }
            """);

        NexaConfiguration configuration = ConfigurationLoader.Load(_directory);

        Assert.Equal(640, configuration.Camera.FrameWidth);
        Assert.Equal(4, configuration.Tracking.IntraOpThreads);
        Assert.True(configuration.Tracking.AllowThreadSpinning);
        Assert.Equal(1200, configuration.Gestures.DwellClickMilliseconds);
        Assert.Equal(720, configuration.Camera.FrameHeight);
        Assert.Equal(1.2, configuration.Filtering.MinCutoffFrequency);
    }

    [Theory]
    [InlineData("""{ "Nexa": { "Camera": { "TargetFps": 0 } } }""", "TargetFps")]
    [InlineData("""{ "Nexa": { "Tracking": { "IntraOpThreads": -1 } } }""", "IntraOpThreads")]
    [InlineData("""{ "Nexa": { "Tracking": { "PalmModelPath": "" } } }""", "PalmModelPath")]
    [InlineData("""{ "Nexa": { "Gestures": { "DwellRadiusPixels": 0 } } }""", "DwellRadiusPixels")]
    [InlineData("""{ "Nexa": { "Gestures": { "WakeHoldSeconds": 0.2 } } }""", "WakeHoldSeconds")]
    [InlineData("""{ "Nexa": { "Gestures": { "SleepAfterSeconds": 4 } } }""", "SleepAfterSeconds")]
    [InlineData("""{ "Nexa": { "Gestures": { "AwaySeconds": 9 } } }""", "AwaySeconds")]
    [InlineData("""{ "Nexa": { "Gestures": { "LockCountdownSeconds": 2 } } }""", "LockCountdownSeconds")]
    [InlineData("""{ "Nexa": { "Filtering": { "MinCutoffFrequency": 0 } } }""", "MinCutoffFrequency")]
    [InlineData("""{ "Nexa": { "Filtering": { "PredictionMilliseconds": 101 } } }""", "PredictionMilliseconds")]
    public void Load_WithInvalidValue_NamesTheSetting(string json, string setting)
    {
        WriteFile(json);

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => ConfigurationLoader.Load(_directory));

        Assert.Contains(setting, error.Message);
    }

    [Fact]
    public void Load_WithMisspelledSetting_ReportsAnError()
    {
        WriteFile("""{ "Nexa": { "Camera": { "FrameWith": 640 } } }""");

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => ConfigurationLoader.Load(_directory));

        Assert.Contains("FrameWith", error.Message);
    }

    // The file and the code once had different values for the click radius.
    [Fact]
    public void Load_ReadsProfiles()
    {
        WriteFile("""
            { "Nexa": { "Profiles": [
              { "App": "POWERPNT", "Off": [ "Scroll" ], "Keys": { "DesktopSwitch.Right": "Right", "DesktopSwitch.Left": "Left" } },
              { "App": "chrome.exe", "Keys": { "TrackSkip.Next": "Alt+Right" } }
            ] } }
            """);

        NexaConfiguration configuration = ConfigurationLoader.Load(_directory);

        Assert.Equal(["POWERPNT", "chrome.exe"], configuration.Profiles.Select(profile => profile.App));
        Assert.Equal(["Scroll"], configuration.Profiles[0].Off);
        Assert.Equal("Alt+Right", configuration.Profiles[1].Keys["TrackSkip.Next"]);
    }

    [Theory]
    [InlineData("""{ "App": "chrome", "Keys": { "Scroll.Up": "Up" } }""", "'Scroll.Up'")]
    [InlineData("""{ "App": "chrome", "Keys": { "TrackSkip.Next": "Alt+Nothing" } }""", "'Alt+Nothing'")]
    [InlineData("""{ "Keys": { "TrackSkip.Next": "Right" } }""", "App")]
    public void Load_WithAnInvalidProfile_NamesTheProblem(string profile, string problem)
    {
        WriteFile($$"""{ "Nexa": { "Profiles": [ {{profile}} ] } }""");

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => ConfigurationLoader.Load(_directory));

        Assert.Contains(problem, error.Message);
    }

    [Fact]
    public void ShippedFile_HasTheSameValuesAsTheCode()
    {
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "appsettings.json")));

        NexaConfiguration shipped = ConfigurationLoader.Load(AppContext.BaseDirectory);

        Assert.Equal(ToJson(new NexaConfiguration()), ToJson(shipped));
    }

    private void WriteFile(string json)
    {
        File.WriteAllText(Path.Combine(_directory, "appsettings.json"), json);
    }

    private static string ToJson(NexaConfiguration configuration)
    {
        return JsonSerializer.Serialize(configuration);
    }
}
