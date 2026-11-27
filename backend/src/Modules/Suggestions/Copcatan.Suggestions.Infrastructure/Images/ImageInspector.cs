using System.Buffers.Binary;

namespace Copcatan.Suggestions.Infrastructure.Images;

public sealed record ImageInfo(string MediaType, int Width, int Height);

/// <summary>
/// Görsel doğrulama (§8): magic bytes ile tür, başlıktan boyut, decompression bomb sınırı. Sunucu görseli hiç
/// çözmez (decode yok) ve yeniden kodlamaz; görsel yalnızca bellekte LLM sağlayıcısına iletilir (ADR-021).
/// </summary>
public static class ImageInspector
{
    public const int MaxBytes = 2 * 1024 * 1024;
    public const int MaxSide = 4096;
    public const long MaxPixels = 16_000_000;

    /// <returns>Geçersizse <c>null</c>.</returns>
    public static ImageInfo? Inspect(ReadOnlySpan<byte> data)
    {
        var info = Png(data) ?? Jpeg(data) ?? WebP(data);
        if (info is null || info.Width <= 0 || info.Height <= 0 || info.Width > MaxSide || info.Height > MaxSide
            || (long)info.Width * info.Height > MaxPixels)
        {
            return null;
        }

        return info;
    }

    private static ImageInfo? Png(ReadOnlySpan<byte> d)
    {
        ReadOnlySpan<byte> sig = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (d.Length < 24 || !d[..8].SequenceEqual(sig) || !d.Slice(12, 4).SequenceEqual("IHDR"u8))
        {
            return null;
        }

        return new ImageInfo("image/png", (int)BinaryPrimitives.ReadUInt32BigEndian(d[16..]), (int)BinaryPrimitives.ReadUInt32BigEndian(d[20..]));
    }

    private static ImageInfo? Jpeg(ReadOnlySpan<byte> d)
    {
        if (d.Length < 4 || d[0] != 0xFF || d[1] != 0xD8 || d[2] != 0xFF)
        {
            return null;
        }

        var i = 2;
        while (i + 9 < d.Length)
        {
            if (d[i] != 0xFF)
            {
                return null;
            }

            var marker = d[i + 1];
            if (marker == 0xFF)
            {
                i++;
                continue;
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(d[(i + 2)..]);
            // SOF0..SOF15 (DHT C4, JPG C8, DAC CC hariç)
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
            {
                return new ImageInfo("image/jpeg", BinaryPrimitives.ReadUInt16BigEndian(d[(i + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(d[(i + 5)..]));
            }

            if (length < 2)
            {
                return null;
            }

            i += 2 + length;
        }

        return null;
    }

    private static ImageInfo? WebP(ReadOnlySpan<byte> d)
    {
        if (d.Length < 30 || !d[..4].SequenceEqual("RIFF"u8) || !d.Slice(8, 4).SequenceEqual("WEBP"u8))
        {
            return null;
        }

        var chunk = d.Slice(12, 4);
        if (chunk.SequenceEqual("VP8X"u8))
        {
            var w = 1 + (d[24] | (d[25] << 8) | (d[26] << 16));
            var h = 1 + (d[27] | (d[28] << 8) | (d[29] << 16));
            return new ImageInfo("image/webp", w, h);
        }

        if (chunk.SequenceEqual("VP8 "u8) && d[23] == 0x9D && d[24] == 0x01 && d[25] == 0x2A)
        {
            return new ImageInfo("image/webp", BinaryPrimitives.ReadUInt16LittleEndian(d[26..]) & 0x3FFF, BinaryPrimitives.ReadUInt16LittleEndian(d[28..]) & 0x3FFF);
        }

        if (chunk.SequenceEqual("VP8L"u8) && d[20] == 0x2F)
        {
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(d[21..]);
            return new ImageInfo("image/webp", (int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1);
        }

        return null;
    }
}
