using System;
using NEXA.Infrastructure.Adapters.Capture.Phone;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Infrastructure.Adapters.Capture.Phone;

/// <summary>
/// Unit tests for <see cref="JpegHeader"/>.
/// </summary>
public class JpegHeaderTests
{
    [Theory]
    [InlineData(1, 1, false)]
    [InlineData(640, 480, false)]
    [InlineData(480, 640, true)]
    [InlineData(1920, 1080, true)]
    public void RealFiles_HaveTheCorrectSize(int width, int height, bool progressive)
    {
        byte[] file = CreateJpeg(width, height, progressive);

        Assert.True(JpegHeader.TryReadSize(file, out int actualWidth, out int actualHeight));
        Assert.Equal((width, height), (actualWidth, actualHeight));
    }

    // Cameras often store additional data before the image.
    [Fact]
    public void AdditionalData_IsSkipped()
    {
        byte[] exif = [0xFF, 0xE1, 0, 6, 0xFF, 0xC0, 0xFF, 0xC0]; // Looks like an image size, but is part of the data
        byte[] comment = [0xFF, 0xFE, 0, 2];
        byte[] jpeg = CreateJpeg(320, 200);

        Assert.True(JpegHeader.TryReadSize([.. jpeg[..2], .. exif, .. comment, .. jpeg[2..]], out int width, out int height));
        Assert.Equal((320, 200), (width, height));
    }

    public static TheoryData<byte[]> InvalidFiles =>
    [
        [],
        [0xFF],
        [0xFF, 0xD8],
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A],              // PNG
        [0xFF, 0xD8, 0x00, 0xC0, 0, 17, 8, 0, 100, 0, 100],            // Not a segment
        [0xFF, 0xD8, 0xFF, 0xC0, 0, 17, 8, 0, 100, 0],                 // Too short
        [0xFF, 0xD8, 0xFF, 0xC0, 0, 6, 8, 0, 100, 0, 100],             // The segment is too short for the size
        [0xFF, 0xD8, 0xFF, 0xC0, 0, 17, 8, 0, 0, 0, 100],              // Height 0
        [0xFF, 0xD8, 0xFF, 0xC0, 0, 17, 8, 0, 100, 0, 0],              // Width 0
        [0xFF, 0xD8, 0xFF, 0xE0, 0, 1, 0xFF, 0xC0, 0, 17, 8, 0, 9, 0, 9], // Length 1 does not even cover itself
        [0xFF, 0xD8, 0xFF, 0xE0, 0xFF, 0xFF, 0, 0],                    // The segment is longer than the file
        [0xFF, 0xD8, 0xFF, 0xDA, 0, 2, 0xFF, 0xC0, 0, 17, 8, 0, 9, 0, 9], // The image data starts before the size
        [0xFF, 0xD8, 0xFF, 0xD9, 0, 2, 0xFF, 0xC0, 0, 17, 8, 0, 9, 0, 9]  // The file ends before the size
    ];

    [Theory]
    [MemberData(nameof(InvalidFiles))]
    public void InvalidFiles_AreRejected(byte[] file)
    {
        Assert.False(JpegHeader.TryReadSize(file, out _, out _));
    }

    // Files from the network can contain anything. None of them may cause an exception.
    [Fact]
    public void DamagedFiles_NeverCauseAnException()
    {
        byte[] jpeg = CreateJpeg(64, 48);
        Random random = new(1234); // Always the same numbers, so that the result can be repeated

        for (int length = 0; length < jpeg.Length; length++)
        {
            JpegHeader.TryReadSize(jpeg.AsSpan(0, length), out _, out _);
        }

        for (int i = 0; i < 20_000; i++)
        {
            byte[] changed = [.. jpeg];
            for (int j = 0; j < 5; j++)
            {
                changed[random.Next(2, changed.Length)] = (byte)random.Next(256);
            }

            if (JpegHeader.TryReadSize(changed, out int width, out int height))
            {
                Assert.True(width > 0 && height > 0);
            }
        }
    }

    private static byte[] CreateJpeg(int width, int height, bool progressive = false)
    {
        using Mat image = new(height, width, MatType.CV_8UC3, Scalar.All(90));
        Cv2.ImEncode(".jpg", image, out byte[] file, new ImageEncodingParam(ImwriteFlags.JpegProgressive, progressive ? 1 : 0));

        // Make sure that OpenCV really created the requested type
        byte type = progressive ? (byte)0xC2 : (byte)0xC0;
        Assert.True(file.AsSpan().IndexOf((ReadOnlySpan<byte>)[0xFF, type]) > 0);
        return file;
    }
}
