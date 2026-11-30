using System.Linq;
using Net.Codecrete.QrCodeGenerator;
using NEXA.Application.Abstractions;
using NEXA.Application.Common;
using OpenCvSharp;

namespace NEXA.Presentation.Overlays;

/// <summary>
/// Draws the image that is shown while there are no frames. If another device has to connect first, it shows a QR code.
/// </summary>
public static class WaitingScreenRenderer
{
    private const int QrCodeBorder = 4;    // A QR code needs a white border that is four modules wide
    private const int QrCodeMaxSize = 560; // In pixels, including the border
    private const int TextLeft = 670;
    private const int LineHeight = 44;

    private static readonly Size ScreenSize = new(1280, 720);
    private static readonly Scalar Title = new(0, 220, 255);
    private static readonly Scalar Text = new(225, 225, 225);

    /// <summary>
    /// Creates the image. The caller has to dispose it.
    /// </summary>
    /// <param name="sourceName">The name of the video source.</param>
    /// <param name="connectInfo">What another device needs to connect, or <c>null</c> if no device has to connect.</param>
    /// <returns>The new image.</returns>
    public static Mat Create(string sourceName, ConnectInfo? connectInfo = null)
    {
        Mat image = new(ScreenSize, MatType.CV_8UC3, new Scalar(25, 25, 25));

        if (connectInfo == null)
        {
            DrawText(image, "Waiting for video...", 100, 340, 1.4, Title);
            DrawText(image, $"Source: {sourceName}", 100, 400, 0.8, Text);
            return image;
        }

        DrawQrCode(image, connectInfo.Url, left: 60, top: 80);
        DrawText(image, "Connect the phone camera", TextLeft, 120, 1.1, Title);

        int y = DrawLines(image, 190, Text,
            "1. Connect the phone to the same network.",
            "2. Scan the code with the phone.",
            "3. The phone shows a warning, because",
            "   NEXA creates its own certificate.",
            "   Compare its SHA-256 fingerprint:");
        y = DrawLines(image, y + 8, Title, FormatFingerprint(connectInfo.CertificateFingerprint));
        DrawLines(image, y + 8, Text,
            "4. Only continue if it is the same.",
            "5. Tap \"Start camera\" and allow access.");

        return image;
    }

    // Four lines with eight pairs of digits, which are easier to compare than one long line
    private static string[] FormatFingerprint(string fingerprint)
    {
        return fingerprint.Chunk(2).Chunk(8)
            .Select(line => "   " + string.Join(' ', line.Select(pair => new string(pair))))
            .ToArray();
    }

    private static void DrawQrCode(Mat image, string content, int left, int top)
    {
        QrCode code = QrCode.EncodeText(content, QrCode.Ecc.Medium);
        int modules = code.Size + 2 * QrCodeBorder;

        using Mat small = new(modules, modules, MatType.CV_8UC3, Scalar.White);
        for (int y = 0; y < code.Size; y++)
        {
            for (int x = 0; x < code.Size; x++)
            {
                if (code.GetModule(x, y))
                {
                    small.Set(y + QrCodeBorder, x + QrCodeBorder, new Vec3b(0, 0, 0));
                }
            }
        }

        // Every module gets the same whole number of pixels, so that its edges stay sharp
        int size = QrCodeMaxSize / modules * modules;
        using Mat target = new(image, new Rect(left, top, size, size));
        Cv2.Resize(small, target, target.Size(), interpolation: InterpolationFlags.Nearest);
    }

    /// <summary>
    /// Draws the lines below each other.
    /// </summary>
    /// <returns>The position of the next line.</returns>
    private static int DrawLines(Mat image, int y, Scalar color, params string[] lines)
    {
        foreach (string line in lines)
        {
            DrawText(image, line, TextLeft, y, 0.8, color);
            y += LineHeight;
        }

        return y;
    }

    private static void DrawText(Mat image, string text, int x, int y, double scale, Scalar color)
    {
        Cv2.PutText(image, TextSanitizer.ToSafeAscii(text), new Point(x, y),
            HersheyFonts.HersheySimplex, scale, color, 2, LineTypes.AntiAlias);
    }
}
