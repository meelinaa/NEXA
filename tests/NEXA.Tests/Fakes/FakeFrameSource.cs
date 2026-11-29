using System.Threading;
using NEXA.Application.Abstractions;
using OpenCvSharp;

namespace NEXA.Tests.Fakes;

/// <summary>
/// Replaces the camera. It always delivers the same image, but only as often as the test allows it.
/// </summary>
public sealed class FakeFrameSource : IFrameSource
{
    private readonly SemaphoreSlim _allowedFrames = new(1);
    private int _readCalls;
    private volatile bool _hasFrames = true;

    /// <summary>Gets or sets a value indicating whether the source can be opened.</summary>
    public bool CanBeOpened { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the camera delivers frames.</summary>
    public bool HasFrames
    {
        get => _hasFrames;
        set => _hasFrames = value;
    }

    /// <summary>Gets the delivered image.</summary>
    public Mat Image { get; } = new(720, 1280, MatType.CV_8UC3, Scalar.All(40));

    /// <summary>Gets how often <see cref="Read"/> was called.</summary>
    public int ReadCalls => Volatile.Read(ref _readCalls);

    /// <inheritdoc/>
    public string Name => "test camera";

    /// <inheritdoc/>
    public ConnectInfo? ConnectInfo { get; set; }

    /// <summary>
    /// Allows one more frame. The first frame is always allowed.
    /// </summary>
    public void AllowFrame()
    {
        _allowedFrames.Release();
    }

    /// <inheritdoc/>
    public bool Open()
    {
        return CanBeOpened;
    }

    /// <inheritdoc/>
    public bool Read(Mat image)
    {
        Interlocked.Increment(ref _readCalls);

        if (!HasFrames || !_allowedFrames.Wait(millisecondsTimeout: 10))
        {
            return false;
        }

        Image.CopyTo(image);
        return true;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Image.Dispose();
        _allowedFrames.Dispose();
    }
}
