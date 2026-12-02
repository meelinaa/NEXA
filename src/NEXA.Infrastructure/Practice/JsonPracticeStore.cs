using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using NEXA.Application.Abstractions;
using NEXA.Domain.Practice;
using Serilog;

namespace NEXA.Infrastructure.Practice;

/// <summary>
/// Saves the results of the practice as a small JSON file, by default <c>%LOCALAPPDATA%\NEXA\practice.json</c>.
/// </summary>
/// <param name="path">Optional path of the file.</param>
public sealed class JsonPracticeStore(string? path = null) : IPracticeStore
{
    private static readonly ILogger Logger = Log.ForContext<JsonPracticeStore>();

    /// <summary>
    /// Gets the path of the file.
    /// </summary>
    public string FilePath { get; } = path ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NEXA", "practice.json");

    /// <inheritdoc />
    public PracticeResults Load()
    {
        if (!File.Exists(FilePath))
        {
            return PracticeResults.Empty();
        }

        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(FilePath), PracticeJson.Default.PracticeResults) ?? PracticeResults.Empty();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Logger.Warning(ex, "The practice results in {Path} cannot be read. They start again.", FilePath);
            return PracticeResults.Empty();
        }
    }

    /// <inheritdoc />
    public void Save(PracticeResults results)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(results, PracticeJson.Default.PracticeResults));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The practice goes on without saving
            Logger.Warning(ex, "The practice results could not be saved in {Path}", FilePath);
        }
    }
}

/// <summary>
/// The JSON format of the practice results, created when building.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PracticeResults))]
internal sealed partial class PracticeJson : JsonSerializerContext;
