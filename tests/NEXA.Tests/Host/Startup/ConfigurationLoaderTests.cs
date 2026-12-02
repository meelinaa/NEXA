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
    [InlineData("""{ "Nexa": { "Filtering": { "MinCutoffFrequency": 0 } } }""", "MinCutoffFrequency")]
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
