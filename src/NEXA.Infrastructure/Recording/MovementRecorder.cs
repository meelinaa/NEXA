using System;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using NEXA.Application.Abstractions;

namespace NEXA.Infrastructure.Recording;

/// <summary>
/// Writes the results of the recognition into a file, one line per frame.
/// </summary>
public sealed class MovementRecorder : IDisposable
{
    // If NEXA does not end normally, at most the frames of about one second are lost
    private const int FramesPerFlush = 30;

    private readonly Stream _file;
    private readonly ZstandardStream _stream;
    private int _unflushedFrames;

    /// <summary>
    /// Initializes a new instance of the <see cref="MovementRecorder"/> class that writes into a stream.
    /// </summary>
    /// <param name="file">The stream. It is disposed with the recorder.</param>
    /// <param name="path">The name of the file for messages.</param>
    internal MovementRecorder(Stream file, string path)
    {
        _file = file;
        Path = path;
        _stream = new ZstandardStream(file, CompressionLevel.Optimal);
        WriteLine(JsonSerializer.SerializeToUtf8Bytes(new RecordingHeader(RecordingFormat.Name, RecordingFormat.Version), RecordingJson.Default.RecordingHeader));
        _stream.Flush();
    }

    /// <summary>
    /// Gets the path of the file.
    /// </summary>
    public string Path { get; }

    /// <summary>
    /// Creates a new recording. An existing file is never overwritten.
    /// </summary>
    /// <param name="path">The path of the new file.</param>
    /// <returns>The recorder.</returns>
    /// <exception cref="IOException">The file already exists or cannot be created.</exception>
    public static MovementRecorder Create(string path)
    {
        if (File.Exists(path))
        {
            throw new IOException($"The file {path} already exists. Choose another name for the recording.");
        }

        string fullPath = System.IO.Path.GetFullPath(path);
        return new MovementRecorder(new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read), fullPath);
    }

    /// <summary>
    /// Adds a frame.
    /// </summary>
    /// <param name="time">The time since the first frame.</param>
    /// <param name="width">The width of the camera image.</param>
    /// <param name="height">The height of the camera image.</param>
    /// <param name="result">The result of the recognition.</param>
    public void Write(TimeSpan time, int width, int height, VisionResult result)
    {
        RecordedFrame frame = RecordingFormat.ToFrame(time, width, height, result);
        WriteLine(JsonSerializer.SerializeToUtf8Bytes(frame, RecordingJson.Default.RecordedFrame));

        if (++_unflushedFrames >= FramesPerFlush)
        {
            _unflushedFrames = 0;
            _stream.Flush();
        }
    }

    /// <summary>
    /// Completes the file.
    /// </summary>
    public void Dispose()
    {
        try
        {
            _stream.Dispose();
        }
        catch (IOException)
        {
            // The end could not be written, for example because the disk is full. The saved frames can still be read.
        }

        _file.Dispose();
    }

    private void WriteLine(byte[] json)
    {
        _stream.Write(json);
        _stream.WriteByte((byte)'\n');
    }
}
