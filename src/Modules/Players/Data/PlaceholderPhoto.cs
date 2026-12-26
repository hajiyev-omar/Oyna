using System.Buffers.Binary;
using System.IO.Compression;

namespace Players.Data;

/// <summary>A drawn face for a seeded player, another color for everyone, so staff have something to compare.</summary>
internal static class PlaceholderPhoto
{
    private const int Size = 240;

    public static byte[] Png(int index)
    {
        var shirt = Color(index * 47 % 360);
        var background = Color((index * 47 + 180) % 360);
        (byte, byte, byte) skin = (224, 182, 150);
        (byte, byte, byte) dark = (40, 32, 28);

        var rows = new byte[Size * (1 + Size * 3)];   // every row starts with its filter: 0
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var (r, g, b) =
                    In(x, y, 95, 100, 7, 7) || In(x, y, 145, 100, 7, 7) || In(x, y, 120, 138, 18, 4) ? dark
                    : In(x, y, 120, 105, 52, 62) ? y < 68 + index % 3 * 8 ? dark : skin
                    : In(x, y, 120, 250, 95, 85) ? shirt
                    : background;
                var at = y * (1 + Size * 3) + 1 + x * 3;
                (rows[at], rows[at + 1], rows[at + 2]) = (r, g, b);
            }
        }

        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(rows);
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, Size);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), Size);
        (header[8], header[9]) = (8, 2);   // 8 bits, RGB
        return [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. Chunk("IHDR"u8, header), .. Chunk("IDAT"u8, packed.ToArray()), .. Chunk("IEND"u8, [])];
    }

    private static bool In(int x, int y, int centerX, int centerY, int radiusX, int radiusY)
    {
        var (dx, dy) = ((double)(x - centerX) / radiusX, (double)(y - centerY) / radiusY);
        return dx * dx + dy * dy <= 1;
    }

    /// <summary>A soft color of this hue.</summary>
    private static (byte, byte, byte) Color(int hue)
    {
        return (Part(0), Part(120), Part(240));

        byte Part(int shift) => (byte)(150 + 70 * Math.Cos((hue - shift) * Math.PI / 180));
    }

    private static byte[] Chunk(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        var chunk = new byte[12 + data.Length];
        BinaryPrimitives.WriteInt32BigEndian(chunk, data.Length);
        type.CopyTo(chunk.AsSpan(4));
        data.CopyTo(chunk.AsSpan(8));
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8 + data.Length), Crc(chunk.AsSpan(4, 4 + data.Length)));
        return chunk;
    }

    private static uint Crc(ReadOnlySpan<byte> bytes)
    {
        var crc = uint.MaxValue;
        foreach (var value in bytes)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) == 0 ? crc >> 1 : (crc >> 1) ^ 0xEDB88320;
            }
        }

        return ~crc;
    }
}
