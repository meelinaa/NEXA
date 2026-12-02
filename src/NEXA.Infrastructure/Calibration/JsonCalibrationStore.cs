using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using NEXA.Application.Abstractions;
using NEXA.Domain.Calibration;
using Serilog;

namespace NEXA.Infrastructure.Calibration;

/// <summary>
/// Saves the calibration as a small JSON file in the local app data of the user, by default
/// <c>%LOCALAPPDATA%\NEXA\calibration.json</c>.
/// </summary>
/// <param name="path">Optional path of the file.</param>
public sealed class JsonCalibrationStore(string? path = null) : ICalibrationStore
{
    private static readonly ILogger Logger = Log.ForContext<JsonCalibrationStore>();

    /// <summary>
    /// Gets the path of the file.
    /// </summary>
    public string FilePath { get; } = path ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NEXA", "calibration.json");

    /// <inheritdoc />
    public CalibrationResult? Load()
    {
        if (!File.Exists(FilePath))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(FilePath), CalibrationJson.Default.CalibrationResult);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Logger.Warning(ex, "The calibration in {Path} cannot be read. The settings from appsettings.json are used.", FilePath);
            return null;
        }
    }

    /// <inheritdoc />
    public void Save(CalibrationResult result)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(result, CalibrationJson.Default.CalibrationResult));
        Logger.Information("The calibration was saved in {Path}", FilePath);
    }
}

/// <summary>
/// The JSON format of the calibration, created when building, so that no reflection is needed.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(CalibrationResult))]
internal sealed partial class CalibrationJson : JsonSerializerContext;
