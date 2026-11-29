using System;
using OpenCvSharp;

namespace NEXA.Infrastructure.Vision.Onnx;

/// <summary>
/// Writes 8-bit RGB images into model input tensors and scales every value to the range 0 to 1.
/// <para>
/// <b>Why it exists:</b> The indexer of <c>DenseTensor</c> allocates an array for every single value, which adds up
/// to several megabytes per frame. Writing directly into the buffer needs no allocations at all.
/// </para>
/// </summary>
internal static class ImageTensorWriter
{
    private const int Channels = 3;

    /// <summary>
    /// Writes the image in height × width × channel order (RGBRGB…).
    /// </summary>
    /// <param name="rgb">The 8-bit RGB image.</param>
    /// <param name="destination">The tensor buffer with exactly height × width × 3 values.</param>
    public static void WriteHwc(Mat rgb, Span<float> destination)
    {
        PixelRows rows = GetRows(rgb, destination);

        for (int y = 0; y < rows.Height; y++)
        {
            ReadOnlySpan<byte> source = rows[y];
            Span<float> target = destination.Slice(y * source.Length, source.Length);

            for (int i = 0; i < source.Length; i++)
            {
                target[i] = source[i] / 255.0f;
            }
        }
    }

    /// <summary>
    /// Writes the image in channel × height × width order (all R values, then all G values, then all B values).
    /// </summary>
    /// <param name="rgb">The 8-bit RGB image.</param>
    /// <param name="destination">The tensor buffer with exactly 3 × height × width values.</param>
    public static void WriteChw(Mat rgb, Span<float> destination)
    {
        PixelRows rows = GetRows(rgb, destination);

        int planeSize = rows.Height * rows.Width;
        Span<float> red = destination[..planeSize];
        Span<float> green = destination.Slice(planeSize, planeSize);
        Span<float> blue = destination.Slice(planeSize * 2, planeSize);

        int target = 0;
        for (int y = 0; y < rows.Height; y++)
        {
            ReadOnlySpan<byte> source = rows[y];

            for (int i = 0; i < source.Length; i += Channels)
            {
                red[target] = source[i] / 255.0f;
                green[target] = source[i + 1] / 255.0f;
                blue[target] = source[i + 2] / 255.0f;
                target++;
            }
        }
    }

    private static unsafe PixelRows GetRows(Mat rgb, Span<float> destination)
    {
        if (rgb.Type() != MatType.CV_8UC3)
        {
            throw new ArgumentException($"Expected an 8-bit image with 3 channels, but got {rgb.Type()}.", nameof(rgb));
        }

        // These Mat members call native code, so they are read only once.
        PixelRows rows = new((byte*)rgb.Data, rgb.Step(), rgb.Cols, rgb.Rows);

        int expected = rows.Height * rows.Width * Channels;
        if (destination.Length != expected)
        {
            throw new ArgumentException($"The tensor has {destination.Length} values, but the image needs {expected}.", nameof(destination));
        }

        return rows;
    }

    /// <summary>
    /// Gives access to the image rows. A Mat can have unused bytes between its rows, so they are read one by one.
    /// </summary>
    private readonly unsafe ref struct PixelRows(byte* data, long step, int width, int height)
    {
        private readonly byte* _data = data;

        public int Width { get; } = width;

        public int Height { get; } = height;

        public ReadOnlySpan<byte> this[int y] => new(_data + y * step, Width * Channels);
    }
}
