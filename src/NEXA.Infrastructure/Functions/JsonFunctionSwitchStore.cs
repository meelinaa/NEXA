using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using NEXA.Application.Abstractions;
using Serilog;

namespace NEXA.Infrastructure.Functions;

/// <summary>
/// Saves which functions are switched on as a small JSON file, by default <c>%LOCALAPPDATA%\NEXA\functions.json</c>.
/// A missing or damaged file counts as the first start.
/// </summary>
/// <param name="path">Optional path of the file.</param>
public sealed class JsonFunctionSwitchStore(string? path = null) : IFunctionSwitchStore
{
    private static readonly ILogger Logger = Log.ForContext<JsonFunctionSwitchStore>();

    /// <summary>
    /// Gets the path of the file.
    /// </summary>
    public string FilePath { get; } = path ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NEXA", "functions.json");

    /// <inheritdoc />
    public IReadOnlyDictionary<string, bool> Load()
    {
        if (!File.Exists(FilePath))
        {
            return new Dictionary<string, bool>();
        }

        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(FilePath), FunctionSwitchJson.Default.DictionaryStringBoolean)
                   ?? [];
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Logger.Warning(ex, "The switched functions in {Path} cannot be read. NEXA starts with the basic functions.", FilePath);
            return new Dictionary<string, bool>();
        }
    }

    /// <inheritdoc />
    public void Save(IReadOnlyDictionary<string, bool> switches)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);

            // Sorted, so that the file is easy to read and does not change without a reason
            SortedDictionary<string, bool> sorted = [with(StringComparer.Ordinal)];
            foreach ((string name, bool isOn) in switches)
            {
                sorted[name] = isOn;
            }

            File.WriteAllText(FilePath, JsonSerializer.Serialize(sorted, FunctionSwitchJson.Default.SortedDictionaryStringBoolean));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // NEXA goes on, it only forgets the change at the next start
            Logger.Warning(ex, "The switched functions could not be saved in {Path}", FilePath);
        }
    }
}

/// <summary>
/// The JSON format of the switched functions, created when building.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(Dictionary<string, bool>))]
[JsonSerializable(typeof(SortedDictionary<string, bool>))]
internal sealed partial class FunctionSwitchJson : JsonSerializerContext;
