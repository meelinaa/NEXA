using System;
using System.IO;
using System.Runtime.InteropServices;
using NEXA.Domain.Abstractions;
using NEXA.Infrastructure.Adapters.Output;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Infrastructure.Adapters.Output;

/// <summary>
/// Tests for <see cref="Win32ScreenshotSink"/>. They use an artificial image in memory instead of the real screen
/// and never change the clipboard.
/// </summary>
public sealed class Win32ScreenshotSinkTests : IDisposable
{
    private const int Width = 64;
    private const int Height = 48;

    private readonly string _directory = Directory.CreateTempSubdirectory("nexa-screenshot-").FullName;
    private readonly IntPtr _source;
    private readonly IntPtr _bitmap;
    private readonly IntPtr _previous;

    public Win32ScreenshotSinkTests()
    {
        // A red image with a blue rectangle in the bottom right corner
        _source = Native.CreateCompatibleDC(IntPtr.Zero);
        _bitmap = Native.CreateBitmap(Width, Height, 1, 32, CreatePixels());
        _previous = Native.SelectObject(_source, _bitmap);
    }

    public void Dispose()
    {
        Native.SelectObject(_source, _previous);
        Native.DeleteObject(_bitmap);
        Native.DeleteDC(_source);
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void Capture_SavesTheWholeImageWithTheRightColors()
    {
        // The directory does not exist yet.
        string directory = Path.Combine(_directory, "Müller", "Screenshots");

        ScreenshotResult result = Win32ScreenshotSink.Capture(_source, Width, Height, directory, copyToClipboard: false);

        Assert.True(result.IsSaved);
        Assert.False(result.CopiedToClipboard);
        Assert.Equal(directory, Path.GetDirectoryName(result.FilePath));

        using Mat image = Cv2.ImDecode(File.ReadAllBytes(result.FilePath!), ImreadModes.Color);
        Assert.Equal(new Size(Width, Height), image.Size());
        Assert.Equal(new Vec3b(0, 0, 255), image.At<Vec3b>(0, 0));
        Assert.Equal(new Vec3b(255, 0, 0), image.At<Vec3b>(Height - 1, Width - 1));
    }

    [Fact]
    public void Capture_WhenTheFileCannotBeSaved_ReportsIt()
    {
        // A file with this name already exists, so no directory can be created.
        string blocked = Path.Combine(_directory, "blocked");
        File.WriteAllText(blocked, string.Empty);

        ScreenshotResult result = Win32ScreenshotSink.Capture(_source, Width, Height, blocked, copyToClipboard: false);

        Assert.False(result.IsSaved);
        Assert.Null(result.FilePath);
    }

    [Fact]
    public void Capture_WithAnInvalidSize_ReportsAFailure()
    {
        ScreenshotResult result = Win32ScreenshotSink.Capture(_source, -5, -5, _directory, copyToClipboard: false);

        Assert.Equal(ScreenshotResult.Failed, result);
        Assert.Empty(Directory.GetFiles(_directory));
    }

    // Bitmaps that were not put on the clipboard used to stay in memory until the program ended.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Capture_ReleasesAllNativeObjects(bool savingFails)
    {
        string directory = Path.Combine(_directory, "target");
        if (savingFails)
        {
            File.WriteAllText(directory, string.Empty);
        }

        Win32ScreenshotSink.Capture(_source, Width, Height, directory, copyToClipboard: false);
        uint before = Native.GetGuiResources(Native.GetCurrentProcess(), Native.GdiObjects);

        for (int i = 0; i < 50; i++)
        {
            Win32ScreenshotSink.Capture(_source, Width, Height, directory, copyToClipboard: false);
        }

        uint after = Native.GetGuiResources(Native.GetCurrentProcess(), Native.GdiObjects);

        // Tests that run at the same time can also create a few objects, but not 50.
        Assert.True(after < before + 25, $"The number of GDI objects grew from {before} to {after}.");
    }

    private static byte[] CreatePixels()
    {
        byte[] pixels = new byte[Width * Height * 4];
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int offset = (y * Width + x) * 4;
                bool isCorner = x >= Width / 2 && y >= Height / 2;
                pixels[offset] = isCorner ? (byte)255 : (byte)0; // Blue
                pixels[offset + 2] = isCorner ? (byte)0 : (byte)255; // Red
                pixels[offset + 3] = 255;
            }
        }

        return pixels;
    }

    private static class Native
    {
        public const uint GdiObjects = 0;

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateBitmap(int width, int height, uint planes, uint bitsPerPixel, byte[] bits);

        [DllImport("gdi32.dll")]
        public static extern IntPtr SelectObject(IntPtr hdc, IntPtr gdiObject);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr gdiObject);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteDC(IntPtr hdc);

        [DllImport("kernel32.dll")]
        public static extern IntPtr GetCurrentProcess();

        [DllImport("user32.dll")]
        public static extern uint GetGuiResources(IntPtr process, uint flags);
    }
}
