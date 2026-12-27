using Common.Files;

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

        return SampleFiles.Png(Size, Size, (x, y) =>
            In(x, y, 95, 100, 7, 7) || In(x, y, 145, 100, 7, 7) || In(x, y, 120, 138, 18, 4) ? dark
            : In(x, y, 120, 105, 52, 62) ? y < 68 + index % 3 * 8 ? dark : skin
            : In(x, y, 120, 250, 95, 85) ? shirt
            : background);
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
}
