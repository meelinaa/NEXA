using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using NEXA.Application.Abstractions;
using NEXA.Application.CustomGestures;
using Serilog;

namespace NEXA.Infrastructure.CustomGestures;

/// <summary>
/// Saves the own gestures as JSON, by default in <c>%LOCALAPPDATA%\NEXA\gestures.json</c>. The action of each gesture
/// can be changed there, for example to <c>{ "keys": "Ctrl+Shift+S" }</c> or <c>{ "path": "calc.exe" }</c>.
/// </summary>
/// <param name="path">Optional path of the file.</param>
public sealed class JsonCustomGestureStore(string? path = null) : ICustomGestureStore
{
    /// <summary>
    /// The settings of the JSON format. The actions are a union type, which .NET 11 reads by the shape of the object.
    /// </summary>
    internal static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },

        // The user edits the file, so "Ctrl+S" stays readable instead of "Ctrl+S"
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly ILogger Logger = Log.ForContext<JsonCustomGestureStore>();

    /// <summary>
    /// Gets the path of the file.
    /// </summary>
    public string FilePath { get; } = path ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NEXA", "gestures.json");

    /// <inheritdoc />
    public IReadOnlyList<CustomGesture> Load()
    {
        if (!File.Exists(FilePath))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<CustomGesture>>(File.ReadAllText(FilePath), Options) ?? [];
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Logger.Warning(ex, "The own gestures in {Path} cannot be read. NEXA works without them.", FilePath);
            return [];
        }
    }

    /// <inheritdoc />
    public void Save(IReadOnlyList<CustomGesture> gestures)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(gestures, Options));
        Logger.Information("{Count} own gestures were saved in {Path}", gestures.Count, FilePath);
    }
}

/// <summary>
/// Starts programs with the shell of Windows, so that files and addresses open with their program.
/// </summary>
public sealed class ShellProgramLauncher : IProgramLauncher
{
    private static readonly ILogger Logger = Log.ForContext<ShellProgramLauncher>();

    /// <inheritdoc />
    public void Start(string path)
    {
        try
        {
            using Process? process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            // A wrong path must not stop NEXA
            Logger.Warning(ex, "{Path} could not be started", path);
        }
    }
}
