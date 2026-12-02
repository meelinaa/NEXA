using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using NEXA.Application.Abstractions;
using Serilog;

namespace NEXA.Infrastructure.Recording;

/// <summary>
/// A recording that was read completely and checked, so that errors appear before the replay starts.
/// </summary>
public sealed class MovementRecording
{
    private const int Landmarks = 21;

    private static readonly ILogger Logger = Log.ForContext<MovementRecording>();

    private readonly List<RecordedFrame> _frames;

    private MovementRecording(string path, List<RecordedFrame> frames)
    {
        Path = path;
        _frames = frames;
    }

    /// <summary>
    /// Gets the path of the file.
    /// </summary>
    public string Path { get; }

    /// <summary>
    /// Gets the number of frames.
    /// </summary>
    public int Count => _frames.Count;

    /// <summary>
    /// Gets the time of the last frame.
    /// </summary>
    public TimeSpan Duration => GetTime(Count - 1);

    /// <summary>
    /// Reads and checks a recording.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>The recording.</returns>
    /// <exception cref="InvalidDataException">The file is not a recording, uses an unknown version or is damaged.</exception>
    public static MovementRecording Load(string path)
    {
        using FileStream file = File.OpenRead(path);
        using ZstandardStream stream = new(file, CompressionMode.Decompress);
        using StreamReader reader = new(stream, new UTF8Encoding(false, throwOnInvalidBytes: true));

        string? first;
        try
        {
            first = reader.ReadLine();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or DecoderFallbackException)
        {
            throw new InvalidDataException($"{path} is not a recording of NEXA.", ex);
        }

        RecordingHeader? header = TryParse(first, RecordingJson.Default.RecordingHeader);
        if (header is not { Format: RecordingFormat.Name })
        {
            throw new InvalidDataException($"{path} is not a recording of NEXA.");
        }

        if (header.Version != RecordingFormat.Version)
        {
            throw new InvalidDataException($"{path} uses version {header.Version} of the format, but this NEXA can only read version {RecordingFormat.Version}.");
        }

        List<RecordedFrame> frames = [];
        for (int line = 2; ; line++)
        {
            string? text;
            try
            {
                text = reader.ReadLine();
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or DecoderFallbackException)
            {
                // The end is missing if NEXA did not end normally. The frames before can still be used.
                Logger.Warning(ex, "The recording ends early after {Count} frames. NEXA probably did not end normally while recording.", frames.Count);
                break;
            }

            if (text == null)
            {
                break;
            }

            RecordedFrame frame = TryParse(text, RecordingJson.Default.RecordedFrame) is { } parsed && IsValid(parsed, frames)
                ? parsed
                : throw new InvalidDataException($"Line {line} of {path} is not a valid frame.");
            frames.Add(frame);
        }

        return frames.Count > 0 ? new MovementRecording(path, frames) : throw new InvalidDataException($"{path} does not contain any frames.");
    }

    /// <summary>
    /// Gets the time of a frame since the first one.
    /// </summary>
    /// <param name="index">The number of the frame, starting at 0.</param>
    /// <returns>The time.</returns>
    public TimeSpan GetTime(int index) => TimeSpan.FromTicks((long)Math.Round(_frames[index].Time * 10));

    /// <summary>
    /// Gets the size of the camera image of a frame.
    /// </summary>
    /// <param name="index">The number of the frame, starting at 0.</param>
    /// <returns>The width and the height.</returns>
    public (int Width, int Height) GetSize(int index) => (_frames[index].Width, _frames[index].Height);

    /// <summary>
    /// Creates the result of the recognition for a frame. Every call returns new objects.
    /// </summary>
    /// <param name="index">The number of the frame, starting at 0.</param>
    /// <returns>The hands and the face.</returns>
    public VisionResult GetResult(int index) => RecordingFormat.ToResult(_frames[index]);

    private static T? TryParse<T>(string? text, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type)
    {
        try
        {
            return string.IsNullOrWhiteSpace(text) ? default : JsonSerializer.Deserialize(text, type);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private static bool IsValid(RecordedFrame frame, List<RecordedFrame> previous)
    {
        return double.IsFinite(frame.Time) && frame.Time >= (previous.Count > 0 ? previous[^1].Time : 0) && frame.Time < 1e12
            && frame.Width is > 0 and <= 10_000 && frame.Height is > 0 and <= 10_000
            && frame.Hands != null && frame.Hands.Length <= 10
            && Array.TrueForAll(frame.Hands, hand => hand != null && Enum.IsDefined(hand.Gesture) && hand.Box?.Length == 4 && hand.Points?.Length == 2 * Landmarks)
            && (frame.Face == null || frame.Face is { Box.Length: 4, Mouth.Length: 2, LeftEar.Length: 2, RightEar.Length: 2 });
    }
}
