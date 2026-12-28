namespace Common.Files;

/// <summary>The type of a file by its first bytes: the name and the header sent by the client prove nothing.</summary>
public static class FileType
{
    public const string Pdf = "application/pdf";
    public const string Jpeg = "image/jpeg";
    public const string Png = "image/png";
    public const string Mp4 = "video/mp4";
    public const string QuickTime = "video/quicktime";

    /// <summary>So many first bytes are enough for both methods.</summary>
    public const int HeaderBytes = 12;

    public static string? Detect(ReadOnlySpan<byte> content) =>
        content.StartsWith("%PDF-"u8) ? Pdf
        : content.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? Jpeg
        : content.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) ? Png
        : null;

    /// <summary>
    /// Apart from <see cref="Detect"/>, so nobody takes a video by accident. Photos of iPhones (HEIC) have the same frame as
    /// MP4 and differ only in the brand.
    /// </summary>
    public static string? DetectVideo(ReadOnlySpan<byte> content)
    {
        if (content.Length < HeaderBytes || !content[4..8].SequenceEqual("ftyp"u8))
        {
            return null;
        }

        var brand = content[8..12];
        return brand.SequenceEqual("qt  "u8) ? QuickTime
            : brand.StartsWith("iso"u8) || brand.StartsWith("mp4"u8) || brand.StartsWith("3gp"u8)
              || brand.SequenceEqual("avc1"u8) || brand.SequenceEqual("M4V "u8) || brand.SequenceEqual("MSNV"u8) ? Mp4
            : null;
    }
}
