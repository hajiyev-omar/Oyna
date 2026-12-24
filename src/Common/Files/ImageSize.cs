using System.Buffers.Binary;

namespace Common.Files;

/// <summary>Width and height of a PNG or JPEG from its header, without decoding the picture.</summary>
public static class ImageSize
{
    /// <summary>Null when the header is broken or is of another type.</summary>
    public static (int Width, int Height)? Read(ReadOnlySpan<byte> content) => FileType.Detect(content) switch
    {
        FileType.Png => Png(content),
        FileType.Jpeg => Jpeg(content),
        _ => null,
    };

    private static (int, int)? Png(ReadOnlySpan<byte> content) =>
        content.Length >= 24 && content[12..16].SequenceEqual("IHDR"u8)
            ? Checked(BinaryPrimitives.ReadUInt32BigEndian(content[16..]), BinaryPrimitives.ReadUInt32BigEndian(content[20..]))
            : null;

    /// <summary>Goes from segment to segment up to the frame header (SOF), which has the size.</summary>
    private static (int, int)? Jpeg(ReadOnlySpan<byte> content)
    {
        var at = 2;
        while (at + 4 <= content.Length && content[at] == 0xFF)
        {
            var marker = content[at + 1];
            if (marker == 0xFF)   // padding between segments
            {
                at++;
                continue;
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(content[(at + 2)..]);
            if (length < 2 || marker is 0xD9 or 0xDA)   // the end or the picture itself, and no frame header before it
            {
                return null;
            }

            // C4, C8 and CC are in the same range but are not frame headers.
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                return at + 9 <= content.Length
                    ? Checked(BinaryPrimitives.ReadUInt16BigEndian(content[(at + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(content[(at + 5)..]))
                    : null;
            }

            at += 2 + length;
        }

        return null;
    }

    private static (int, int)? Checked(uint width, uint height) =>
        width is > 0 and <= int.MaxValue && height is > 0 and <= int.MaxValue ? ((int)width, (int)height) : null;
}
