using NEXA.Application.Abstractions;
using NEXA.Presentation.Overlays;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Presentation.Overlays;

/// <summary>
/// Unit tests for <see cref="WaitingScreenRenderer"/>. OpenCV reads the QR code like a phone does.
/// </summary>
public class WaitingScreenRendererTests
{
    internal static readonly ConnectInfo Example = new(
        "https://192.168.1.2:50000/#0123456789abcdef0123456789abcdef",
        "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF");

    private readonly WaitingScreenRenderer _renderer = new();

    [Theory]
    [InlineData("https://10.0.0.5:1024/#0123456789abcdef0123456789abcdef")]
    [InlineData("https://192.168.178.123:65535/#ffffffffffffffffffffffffffffffff")]
    public void QrCode_ContainsTheCompleteAddress(string url)
    {
        using Mat image = _renderer.Create("phone camera", Example with { Url = url });

        Assert.Equal(url, ReadQrCode(image));
    }

    // With only a part of the fingerprint, an attacker could create a certificate in which this part is the same.
    [Fact]
    public void EveryDigitOfTheFingerprint_IsVisible()
    {
        string fingerprint = Example.CertificateFingerprint;
        using Mat image = _renderer.Create("phone camera", Example);

        for (int i = 0; i < fingerprint.Length; i++)
        {
            string changed = fingerprint[..i] + (fingerprint[i] == '8' ? '1' : '8') + fingerprint[(i + 1)..];
            using Mat other = _renderer.Create("phone camera", Example with { CertificateFingerprint = changed });

            Assert.True(Cv2.Norm(image, other) > 0, $"Digit {i + 1} is not visible.");
        }
    }

    // D is one of the widest digits. If any text was cut off, it would reach the edge.
    [Fact]
    public void AllText_FitsOnTheScreen()
    {
        using Mat image = _renderer.Create("phone camera", Example with { CertificateFingerprint = new string('D', 64) });
        using Mat right = new(image, new Rect(image.Width - 20, 0, 20, image.Height));
        using Mat bottom = new(image, new Rect(0, image.Height - 20, image.Width, 20));

        Assert.Equal(Scalar.All(25), WithoutAlpha(right.Mean()));
        Assert.Equal(Scalar.All(25), WithoutAlpha(bottom.Mean()));

        static Scalar WithoutAlpha(Scalar color) => new(color.Val0, color.Val1, color.Val2, 25);
    }

    [Fact]
    public void WhenNoDeviceHasToConnect_ThereIsNoQrCode()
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
