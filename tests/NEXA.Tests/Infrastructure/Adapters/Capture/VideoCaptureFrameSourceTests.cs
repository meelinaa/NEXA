using System;
using System.IO;
using Microsoft.Extensions.Time.Testing;
using NEXA.Application.Configuration;
using NEXA.Infrastructure.Adapters.Capture;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Infrastructure.Adapters.Capture;

/// <summary>
/// Unit tests for <see cref="VideoCaptureFrameSource"/>. A small video file replaces the network stream.
/// </summary>
public sealed class VideoCaptureFrameSourceTests : IDisposable
{
    private const int FrameCount = 5;

    private readonly string _directory = Directory.CreateTempSubdirectory("nexa-video-").FullName;
    private readonly FakeTimeProvider _time = new();
    private readonly VideoCaptureFrameSource _source;
    private readonly Mat _frame = new();

    public VideoCaptureFrameSourceTests()
    {
        string path = Path.Combine(_directory, "test.avi");
        using (VideoWriter writer = new(path, FourCC.MJPG, 10, new Size(320, 240)))
        using (Mat image = new(240, 320, MatType.CV_8UC3, new Scalar(0, 200, 0)))
        {
            for (int i = 0; i < FrameCount; i++)
            {
                writer.Write(image);
            }
        }

        _source = VideoCaptureFrameSource.ForStream(path, _time);
    }

    public void Dispose()
    {
        _source.Dispose(); // The file can only be deleted after it has been closed
        _frame.Dispose();
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void Stream_DeliversItsFrames()
    {
        Assert.True(_source.Open());

        Assert.True(_source.Read(_frame));

        Assert.Equal(new Size(320, 240), _frame.Size());
    }

    [Fact]
    public void Read_BeforeOpen_ReturnsNoFrame()
    {
        _time.Advance(TimeSpan.FromMinutes(1));

        Assert.False(_source.Read(_frame));
    }

    [Fact]
    public void MissingStream_CannotBeOpened()
    {
        using VideoCaptureFrameSource missing = VideoCaptureFrameSource.ForStream(Path.Combine(_directory, "missing.avi"));

        Assert.False(missing.Open());
        Assert.False(missing.Read(_frame));
    }

    // At the end of the file there are no more frames, as when a connection is lost.
    [Fact]
    public void AfterThreeSecondsWithoutFrames_TheStreamIsOpenedAgain()
    {
        Assert.True(_source.Open());
        for (int i = 0; i < FrameCount; i++)
        {
            Assert.True(_source.Read(_frame));
        }

        _time.Advance(VideoCaptureFrameSource.ReconnectDelay - TimeSpan.FromMilliseconds(1));
        Assert.False(_source.Read(_frame));
        Assert.False(_source.Read(_frame));

        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.False(_source.Read(_frame)); // This call opens the stream again
        Assert.True(_source.Read(_frame));
    }

    // Opening a slow stream can take longer than the wait. An earlier version then opened it again right away.
    [Fact]
    public void TimeToOpenTheSource_DoesNotCountAsTimeWithoutFrames()
    {
        int openings = 0;
        using VideoCaptureFrameSource slow = new("slow stream", () =>
        {
            openings++;
            _time.Advance(VideoCaptureFrameSource.ReconnectDelay * 2);
            return new VideoCapture();
        }, _time);

        Assert.False(slow.Open());
        Assert.False(slow.Read(_frame));
        Assert.Equal(1, openings);

        _time.Advance(VideoCaptureFrameSource.ReconnectDelay);
        Assert.False(slow.Read(_frame));
        Assert.Equal(2, openings);
    }

    // Without the wait, the source would be opened again for every frame.
    [Fact]
    public void AfterAnErrorWhileOpening_TheNextAttemptAlsoWaits()
    {
        int attempts = 0;
        using VideoCaptureFrameSource broken = new("broken stream", () =>
        {
            attempts++;
            throw new InvalidOperationException("Test");
        }, _time);

        Assert.Throws<InvalidOperationException>(() => broken.Open());
        Assert.False(broken.Read(_frame));
        Assert.Equal(1, attempts);

        _time.Advance(VideoCaptureFrameSource.ReconnectDelay);
        Assert.Throws<InvalidOperationException>(() => broken.Read(_frame));
        Assert.False(broken.Read(_frame));
        Assert.Equal(2, attempts);
    }

    [Fact]
    public void AfterDispose_TheStreamIsNotOpenedAgain()
    {
        Assert.True(_source.Open());
        _source.Dispose();

        _time.Advance(TimeSpan.FromMinutes(1));

        Assert.False(_source.Read(_frame));
        Assert.False(_source.Read(_frame));
    }

    // The name appears in the log and must not contain any passwords.
    [Theory]
    [InlineData("http://192.168.1.50:8080/video", "stream http://192.168.1.50:8080")]
    [InlineData("rtsp://user:secret@camera.local:554/live", "stream rtsp://camera.local:554")]
    [InlineData("http://camera.local/video?password=secret", "stream http://camera.local")]
    public void StreamName_ContainsNoCredentials(string address, string expectedName)
    {
        using VideoCaptureFrameSource source = VideoCaptureFrameSource.ForStream(address);

        Assert.Equal(expectedName, source.Name);
    }

    [Fact]
    public void Names_OfFilesAndWebcams()
    {
        using VideoCaptureFrameSource webcam = VideoCaptureFrameSource.ForWebcam(2, new CameraOptions());

        Assert.Equal("stream test.avi", _source.Name);
        Assert.Equal("webcam 2", webcam.Name);
    }
}
