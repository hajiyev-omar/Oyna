using System.Globalization;

namespace Fields.Domain;

/// <summary>
/// Local clock time as minutes from the midnight that starts the working day, in steps of 30. A field open past
/// midnight closes at 1440 + x: 26:00 inside, "02:00" for people.
/// </summary>
internal static class LocalHours
{
    public const int Day = 24 * 60;
    public const int Step = 30;
    public const int LatestClose = Day + (6 * 60);

    /// <summary>"08:00" → 480, "24:00" → 1440, null when it is not a time on the half hour.</summary>
    public static int? Parse(string? text)
    {
        if (text == "24:00")
        {
            return Day;
        }

        return TimeOnly.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
               && time.Minute % Step == 0
            ? (time.Hour * 60) + time.Minute
            : null;
    }

    /// <summary>Opening and closing minutes; a closing time not after the opening one, up to 06:00, is the next day.</summary>
    public static (int Opens, int Closes)? ParseRange(string? opensAt, string? closesAt)
    {
        if (Parse(opensAt) is not { } opens || Parse(closesAt) is not { } closes || opens == Day)
        {
            return null;
        }

        if (closes <= opens)
        {
            closes += Day;
        }

        return closes <= LatestClose ? (opens, closes) : null;
    }

    /// <summary>A start can be at midnight: "00:00", while an end there is "24:00".</summary>
    public static string FormatStart(int minutes) => Format(minutes >= Day ? minutes - Day : minutes);

    public static string Format(int minutes)
    {
        var shown = minutes > Day ? minutes - Day : minutes;
        return string.Create(CultureInfo.InvariantCulture, $"{shown / 60:00}:{shown % 60:00}");
    }
}
