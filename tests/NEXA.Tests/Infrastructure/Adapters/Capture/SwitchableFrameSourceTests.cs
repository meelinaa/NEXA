using System;
using System.IO;
using NEXA.Infrastructure.Adapters.Capture;
using NEXA.Tests.Fakes;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Infrastructure.Adapters.Capture;

/// <summary>
/// Unit tests for <see cref="SwitchableFrameSource"/>. A fake replaces the webcam, so no real camera is opened.
/// </summary>
public sealed class SwitchableFrameSourceTests : IDisposable
{
    private readonly FakeFrameSource _webcam = new();
    private readonly SwitchableFrameSource _switchableSource;

    public SwitchableFrameSourceTests()
    {
        _switchableSource = new SwitchableFrameSource(_webcam);
    }

    public void Dispose()
    {
        _switchableSource.Dispose();
    }

    // [R]IGHT-BICEP: Default mode is LocalWebcam.
    [Fact]
    public void Constructor_DefaultMode_IsLocalWebcam()
    {
        Assert.Equal(CameraSourceMode.LocalWebcam, _switchableSource.CurrentMode);
        Assert.Same(_webcam, _switchableSource.WebcamSource);
        Assert.NotNull(_switchableSource.RemoteSource);
        Assert.False(_webcam.IsOpenCalled);
    }

    // RIGHT-B[I]CEP: Inverting mode to SmartphoneStream switches active provider and receiver state.
    [Fact]
    public void SwitchMode_ToSmartphoneStream_ActivatesRemoteReceiver()
    {
        // Act
        bool switched = _switchableSource.SwitchMode(CameraSourceMode.SmartphoneStream);

        // Assert
        Assert.True(switched);
        Assert.Equal(CameraSourceMode.SmartphoneStream, _switchableSource.CurrentMode);
        Assert.True(_switchableSource.RemoteSource.IsReceiverRunning);
        Assert.False(_webcam.IsOpenCalled);
    }

    // RIGHT-BI[C]EP: Ingesting frame into remote source reads out through SwitchableFrameSource when in SmartphoneStream mode.
    [Fact]
    public void Read_InSmartphoneMode_ReadsFromRemoteSource()
    {
        // Arrange
        _switchableSource.SwitchMode(CameraSourceMode.SmartphoneStream);
        using Mat synthetic = new(480, 640, MatType.CV_8UC3, new Scalar(100, 200, 50));
        Cv2.ImEncode(".jpg", synthetic, out byte[] jpgBytes);
        _switchableSource.RemoteSource.IngestEncodedFrame(jpgBytes);

        // Act
        using Mat dest = new();
        bool readSuccess = _switchableSource.Read(dest);

        // Assert
        Assert.True(readSuccess);
        Assert.False(dest.Empty());
        Assert.Equal(480, dest.Rows);
        Assert.Equal(640, dest.Cols);
    }

    // RIGHT-[B]OUNDARY: Switching to the same mode does not open the webcam again.
    [Fact]
    public void SwitchMode_SameMode_DoesNotReopenTheWebcam()
    {
        _switchableSource.Open(0);

        bool result = _switchableSource.SwitchMode(CameraSourceMode.LocalWebcam);

        Assert.True(result);
        Assert.Equal(1, _webcam.OpenCallCount);
    }

    // Program connects the stream before the engine calls Open. That call must not replace the stream.
    [Fact]
    public void Open_AfterConnectingAStream_KeepsTheStream()
    {
        string directory = Directory.CreateTempSubdirectory("nexa-video-").FullName;
        try
        {
            string video = CreateGreenVideo(directory);
            Assert.True(_switchableSource.ConnectToRemoteStream(video));

            bool opened = _switchableSource.Open(0);
            using Mat frame = new();
            bool read = _switchableSource.Read(frame);

            Assert.True(opened);
            Assert.True(read);
            Assert.Equal(240, frame.Rows);
            Assert.Equal(320, frame.Cols);
            Assert.False(_switchableSource.RemoteSource.IsReceiverRunning);
        }
        finally
        {
            // The video file can only be deleted after it has been closed.
            _switchableSource.Dispose();
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Open_AfterAFailedStream_DoesNotStartTheReceiver()
    {
        string missing = Path.Combine(Path.GetTempPath(), $"nexa-{Guid.NewGuid():N}.avi");
        Assert.False(_switchableSource.ConnectToRemoteStream(missing));

        bool opened = _switchableSource.Open(0);

        Assert.False(opened);
        Assert.False(_switchableSource.RemoteSource.IsReceiverRunning);
    }

    // The engine opens the source again after --phone has started the receiver.
    [Fact]
    public void Open_WhenTheReceiverIsRunning_KeepsItsAddress()
    {
        _switchableSource.SwitchMode(CameraSourceMode.SmartphoneStream);
        string? address = _switchableSource.RemoteSource.SmartphoneConnectUrl;

        bool opened = _switchableSource.Open(1);

        Assert.True(opened);
        Assert.Equal(address, _switchableSource.RemoteSource.SmartphoneConnectUrl);
    }

    private static string CreateGreenVideo(string directory)
    {
        string path = Path.Combine(directory, "green.avi");
        using VideoWriter writer = new(path, FourCC.MJPG, 10, new Size(320, 240));
        using Mat green = new(240, 320, MatType.CV_8UC3, new Scalar(0, 200, 0));

        for (int i = 0; i < 10; i++)
        {
            writer.Write(green);
        }

        return path;
    }
}
