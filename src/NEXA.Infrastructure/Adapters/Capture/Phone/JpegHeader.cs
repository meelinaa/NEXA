using System;
using System.Buffers.Binary;

namespace NEXA.Infrastructure.Adapters.Capture.Phone;

/// <summary>
/// Reads the size of a JPEG image without decoding it. Even a small file can contain an image that needs several
/// gigabytes of memory when it is decoded.
/// </summary>
internal static class JpegHeader
{
    /// <summary>
    /// Reads the size of the image. Unusual or damaged files are rejected.
    /// </summary>
    /// <param name="data">The content of the file.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <returns><c>true</c> if the data starts like a valid JPEG file.</returns>
    public static bool TryReadSize(ReadOnlySpan<byte> data, out int width, out int height)
    {
        width = 0;
        height = 0;

        if (!data.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8]))
        {
            return false;
        }

        // The file consists of segments. Each one starts with 0xFF, its type and its length.
        ReadOnlySpan<byte> rest = data[2..];
        while (rest.Length >= 4 && rest[0] == 0xFF)
        {
            byte type = rest[1];
            int length = BinaryPrimitives.ReadUInt16BigEndian(rest[2..]);

            if (IsStartOfFrame(type))
            {
                // Length (2 bytes), bits per color (1), height (2), width (2)
                if (length < 7 || rest.Length < 9)
                {
                    return false;
                }

                height = BinaryPrimitives.ReadUInt16BigEndian(rest[5..]);
                width = BinaryPrimitives.ReadUInt16BigEndian(rest[7..]);
                return width > 0 && height > 0;
            }

            // The image data must not start before the size is known. The length includes its own two bytes.
            if (!HasLength(type) || length < 2 || rest.Length < 2 + length)
            {
                return false;
            }

            rest = rest[(2 + length)..];
        }

        return false;
    }

    // C4, C8 and CC are in the same range, but have a different meaning
    private static bool IsStartOfFrame(byte type)
    {
        return type is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC);
    }

    // Tables, application data (such as Exif) and comments
    private static bool HasLength(byte type)
    {
        return type is 0xC4 or 0xCC or (>= 0xDB and <= 0xEF) or 0xFE;
    }
}
