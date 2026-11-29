using NEXA.Presentation.Overlays;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Presentation.Overlays;

/// <summary>
/// Unit tests for <see cref="WaitingScreenRenderer"/>. OpenCV reads the QR code like a phone does.
/// </summary>
public class WaitingScreenRendererTests
{
    private readonly WaitingScreenRenderer _renderer = new();

    [Theory]
    [InlineData("https://10.0.0.5:1024/#0123456789abcdef0123456789abcdef")]
    [InlineData("https://192.168.178.123:65535/#ffffffffffffffffffffffffffffffff")]
    public void QrCode_ContainsTheCompleteAddress(string url)
    {
        using Mat image = _renderer.Create("phone camera", url);

        Assert.Equal(url, ReadQrCode(image));
    }

    [Fact]
    public void WithoutAnAddress_ThereIsNoQrCode()
    {
        using Mat image = _renderer.Create("webcam 0");

        Assert.Equal(string.Empty, ReadQrCode(image));
        Assert.Equal(new Size(1280, 720), image.Size());
    }

    internal static string ReadQrCode(Mat image)
    {
        using QRCodeDetector detector = new();
        return detector.DetectAndDecode(image, out _);
    }
}
