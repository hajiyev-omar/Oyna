using Common.Text;

namespace Access.Domain;

/// <summary>"Bu gün" of the scanner: from 06:00 to 06:00 in Baku, so a match at 01:00 belongs to the evening before.</summary>
internal readonly record struct WorkingDay(DateOnly Date)
{
    private static readonly TimeSpan Starts = TimeSpan.FromHours(6);

    public DateTimeOffset From => BakuTime.DayStart(Date) + Starts;

    public DateTimeOffset To => BakuTime.DayStart(Date.AddDays(1)) + Starts;

    public static WorkingDay Of(DateTimeOffset at) => new(DateOnly.FromDateTime((BakuTime.Local(at) - Starts).DateTime));

    /// <summary>Also a match whose entry is open now, when the day changes in the middle of it.</summary>
    public static bool IsToday(DateTimeOffset startsAt, DateTimeOffset entryOpensAt, DateTimeOffset endsAt, DateTimeOffset now) =>
        Of(startsAt) == Of(now) || (entryOpensAt <= now && now < endsAt);
}
