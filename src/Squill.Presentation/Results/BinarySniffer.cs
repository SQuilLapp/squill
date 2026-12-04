using System.Buffers.Binary;

namespace Squill.Presentation.Results;

/// <summary>The kinds of binary content <see cref="BinarySniffer"/> recognises from the first bytes.</summary>
public enum BinaryType
{
    /// <summary>No known signature.</summary>
    Unknown,

    /// <summary>A PNG image.</summary>
    Png,

    /// <summary>A JPEG image.</summary>
    Jpeg,

    /// <summary>A GIF image.</summary>
    Gif,

    /// <summary>A BMP image.</summary>
    Bmp,

    /// <summary>A WebP image.</summary>
    WebP,

    /// <summary>A Windows icon.</summary>
    Ico,

    /// <summary>A PDF document.</summary>
    Pdf,

    /// <summary>A ZIP archive.</summary>
    Zip,

    /// <summary>A gzip stream.</summary>
    Gzip,

    /// <summary>A SQLite database file.</summary>
    Sqlite,
}

/// <summary>Recognises binary content by its magic bytes and reads image sizes from their headers, without decoding anything.</summary>
public static class BinarySniffer
{
    private static ReadOnlySpan<byte> SqliteSignature => [0x53, 0x51, 0x4C, 0x69, 0x74, 0x65, 0x20, 0x66, 0x6F, 0x72, 0x6D, 0x61, 0x74, 0x20, 0x33, 0x00];

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Finds the type of a binary value.</summary>
    /// <param name="bytes">The value; only its first bytes are read.</param>
    /// <returns>The recognised type, or <see cref="BinaryType.Unknown"/>.</returns>
    public static BinaryType Detect(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith(PngSignature))
            return BinaryType.Png;
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
            return BinaryType.Jpeg;
        if (bytes.StartsWith("GIF87a"u8) || bytes.StartsWith("GIF89a"u8))
            return BinaryType.Gif;
        if (bytes.StartsWith("BM"u8) && bytes.Length >= 26)
            return BinaryType.Bmp;
        if (bytes.Length >= 12 && bytes.StartsWith("RIFF"u8) && bytes[8..].StartsWith("WEBP"u8))
            return BinaryType.WebP;
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0, 0, 1, 0]))
            return BinaryType.Ico;
        if (bytes.StartsWith("%PDF-"u8))
            return BinaryType.Pdf;
        if (bytes.StartsWith((ReadOnlySpan<byte>)[(byte)'P', (byte)'K', 3, 4]) || bytes.StartsWith((ReadOnlySpan<byte>)[(byte)'P', (byte)'K', 5, 6]))
            return BinaryType.Zip;
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0x1F, 0x8B]))
            return BinaryType.Gzip;
        if (bytes.StartsWith(SqliteSignature))
            return BinaryType.Sqlite;
        return BinaryType.Unknown;
    }

    /// <summary>Gets the file extension, without the dot, a value of a type is saved with.</summary>
    /// <param name="type">The detected type.</param>
    /// <returns>The extension; <c>bin</c> for <see cref="BinaryType.Unknown"/>.</returns>
    public static string Extension(BinaryType type) => type switch
    {
        BinaryType.Png => "png",
        BinaryType.Jpeg => "jpg",
        BinaryType.Gif => "gif",
        BinaryType.Bmp => "bmp",
        BinaryType.WebP => "webp",
        BinaryType.Ico => "ico",
        BinaryType.Pdf => "pdf",
        BinaryType.Zip => "zip",
        BinaryType.Gzip => "gz",
        BinaryType.Sqlite => "sqlite",
        _ => "bin",
    };

    /// <summary>Gets whether a type is a picture the heads can draw.</summary>
    /// <param name="type">The detected type.</param>
    /// <returns><see langword="true"/> for PNG, JPEG, GIF, BMP and WebP.</returns>
    public static bool IsImage(BinaryType type) => type is BinaryType.Png or BinaryType.Jpeg or BinaryType.Gif or BinaryType.Bmp or BinaryType.WebP;

    /// <summary>Reads the pixel size of an image from its header.</summary>
    /// <param name="bytes">The whole image, or at least its header.</param>
    /// <param name="type">The type found by <see cref="Detect"/>.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <returns><see langword="false"/> when <paramref name="type"/> is not an image or the header is cut or malformed.</returns>
    public static bool TryReadDimensions(ReadOnlySpan<byte> bytes, BinaryType type, out int width, out int height)
    {
        (width, height) = type switch
        {
            BinaryType.Png when bytes.Length >= 24 => (BinaryPrimitives.ReadInt32BigEndian(bytes[16..]), BinaryPrimitives.ReadInt32BigEndian(bytes[20..])),
            BinaryType.Gif when bytes.Length >= 10 => (BinaryPrimitives.ReadUInt16LittleEndian(bytes[6..]), BinaryPrimitives.ReadUInt16LittleEndian(bytes[8..])),
            BinaryType.Bmp when bytes.Length >= 26 => (BinaryPrimitives.ReadInt32LittleEndian(bytes[18..]), Math.Abs(BinaryPrimitives.ReadInt32LittleEndian(bytes[22..]))),
            BinaryType.Jpeg => JpegSize(bytes),
            BinaryType.WebP => WebPSize(bytes),
            _ => (0, 0),
        };
        return width > 0 && height > 0;
    }

    // Walks the marker segments to the first start-of-frame marker.
    private static (int, int) JpegSize(ReadOnlySpan<byte> b)
    {
        var i = 2;
        while (i + 9 < b.Length)
        {
            if (b[i] != 0xFF)
            {
                i++;
                continue;
            }

            var marker = b[i + 1];
            if (marker == 0xFF)
            {
                i++;
                continue;
            }

            if (marker is 0xD8 or 0x01 or (>= 0xD0 and <= 0xD7))
            {
                i += 2;
                continue;
            }

            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
                return (BinaryPrimitives.ReadUInt16BigEndian(b[(i + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(b[(i + 5)..]));
            i += 2 + BinaryPrimitives.ReadUInt16BigEndian(b[(i + 2)..]);
        }

        return (0, 0);
    }

    private static (int, int) WebPSize(ReadOnlySpan<byte> b)
    {
        if (b.Length < 30)
            return (0, 0);
        if (b[12..].StartsWith("VP8 "u8))
            return (BinaryPrimitives.ReadUInt16LittleEndian(b[26..]) & 0x3FFF, BinaryPrimitives.ReadUInt16LittleEndian(b[28..]) & 0x3FFF);
        if (b[12..].StartsWith("VP8X"u8))
            return (1 + (b[24] | b[25] << 8 | b[26] << 16), 1 + (b[27] | b[28] << 8 | b[29] << 16));
        if (b[12..].StartsWith("VP8L"u8) && b[20] == 0x2F)
        {
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(b[21..]);
            return ((int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1);
        }

        return (0, 0);
    }
}
