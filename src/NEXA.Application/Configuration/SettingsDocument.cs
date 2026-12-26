using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NEXA.Application.Configuration;

/// <summary>
/// The file <c>appsettings.json</c> as a document, so that the settings window changes single values and keeps
/// everything else, also settings it does not know.
/// </summary>
public sealed class SettingsDocument
{
    private static readonly JsonSerializerOptions ReadOptions = new() { PropertyNameCaseInsensitive = true };
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    private readonly JsonObject _root;

    private SettingsDocument(JsonObject root)
    {
        _root = root;
    }

    /// <summary>
    /// Reads the text of the file. An empty text starts an empty document.
    /// </summary>
    /// <param name="json">The text of <c>appsettings.json</c>.</param>
    /// <returns>The document.</returns>
    /// <exception cref="JsonException">The text is not a JSON object.</exception>
    public static SettingsDocument Parse(string json)
    {
        JsonNode? root = string.IsNullOrWhiteSpace(json)
            ? new JsonObject()
            : JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
        return new SettingsDocument(root as JsonObject ?? throw new JsonException("appsettings.json must contain a JSON object."));
    }

    /// <summary>
    /// Returns a value, for example <c>Gestures:DwellClickMilliseconds</c>.
    /// </summary>
    /// <param name="path">The path below the section <c>Nexa</c>, separated by colons.</param>
    /// <returns>The value as text, or <c>null</c> if it is not in the file.</returns>
    public string? Get(string path)
    {
        JsonNode? node = _root[NexaConfiguration.SectionName];
        foreach (string part in path.Split(':'))
        {
            node = node is JsonObject section ? section[part] : null;
        }

        return node switch
        {
            null => null,
            JsonValue value when value.TryGetValue(out string? text) => text,
            _ => node.ToJsonString()
        };
    }

    /// <summary>
    /// Changes a value. Missing sections are added.
    /// </summary>
    /// <param name="path">The path below the section <c>Nexa</c>, separated by colons.</param>
    /// <param name="value">The new value: a number, a Boolean or a text.</param>
    public void Set(string path, object value)
    {
        string[] parts = path.Split(':');
        JsonObject section = GetOrAdd(_root, NexaConfiguration.SectionName);
        for (int i = 0; i < parts.Length - 1; i++)
        {
            section = GetOrAdd(section, parts[i]);
        }

        section[parts[^1]] = value switch
        {
            bool flag => JsonValue.Create(flag),
            int number => JsonValue.Create(number),
            double number => JsonValue.Create(Math.Round(number, 4)),
            float number => JsonValue.Create(Math.Round((double)number, 4)),
            string text => JsonValue.Create(text),
            _ => throw new ArgumentException($"{value.GetType().Name} is not a value of the settings.", nameof(value))
        };
    }

    /// <summary>
    /// Checks the document with the same rules as the start of NEXA.
    /// </summary>
    /// <returns>A text for each problem, or an empty list.</returns>
    public IReadOnlyList<string> Validate()
    {
        try
        {
            string section = _root[NexaConfiguration.SectionName]?.ToJsonString() ?? "{}";
            NexaConfiguration configuration = JsonSerializer.Deserialize<NexaConfiguration>(section, ReadOptions) ?? new NexaConfiguration();
            return ConfigurationRules.Validate(configuration);
        }
        catch (JsonException ex)
        {
            return [string.Create(CultureInfo.InvariantCulture, $"A value has the wrong type: {ex.Message}")];
        }
    }

    /// <summary>
    /// Returns the text of the file.
    /// </summary>
    /// <returns>The JSON text.</returns>
    public override string ToString() => _root.ToJsonString(WriteOptions);

    private static JsonObject GetOrAdd(JsonObject parent, string name)
    {
        if (parent[name] is JsonObject existing)
        {
            return existing;
        }

        JsonObject created = [];
        parent[name] = created;
        return created;
    }
}
