using System;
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
}
