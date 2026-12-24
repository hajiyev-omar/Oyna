using Fields.Contracts;

namespace Fields.Domain;

/// <summary>Checks a period against the working hours and adds up the price grid.</summary>
internal static class SlotPricing
{
    public const int MinBookingMinutes = 60;

    public static (SlotQuoteStatus Status, long PriceMinor) Quote(
        TimeZoneInfo zone,
        IReadOnlyCollection<OpeningHours> hours,
        IReadOnlyCollection<HourPrice> prices,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt)
    {
        var start = TimeZoneInfo.ConvertTime(startsAt, zone);
        var length = endsAt - startsAt;
        if (start.Ticks % TimeSpan.FromMinutes(LocalHours.Step).Ticks != 0
            || length.Ticks % TimeSpan.FromMinutes(LocalHours.Step).Ticks != 0
            || length < TimeSpan.FromMinutes(MinBookingMinutes)
            || length > TimeSpan.FromDays(1))
        {
            return (SlotQuoteStatus.InvalidPeriod, 0);
        }

        long total = 0;
        for (var at = start; at < start + length; at = at.AddMinutes(LocalHours.Step))
        {
            // Closed, or an open hour without a price: a hole in the grid is not for sale until the owner fills it.
            if (PricePerHour(at.DateTime, hours, prices) is not { } price)
            {
                return (SlotQuoteStatus.OutsideOpeningHours, 0);
            }

            total += price * LocalHours.Step / 60;   // whole AZN per hour, so half an hour is exact
        }

        return (SlotQuoteStatus.Available, total);
    }

    /// <summary>
    /// The day itself, or the night that began the day before: 01:00 on Saturday is 25:00 of Friday. Step by step, so a
    /// field open around the clock can be booked across midnight.
    /// </summary>
    private static long? PricePerHour(
        DateTime at, IReadOnlyCollection<OpeningHours> hours, IReadOnlyCollection<HourPrice> prices)
    {
        var minute = (int)at.TimeOfDay.TotalMinutes;
        return Find(at.DayOfWeek, minute) ?? Find(at.AddDays(-1).DayOfWeek, minute + LocalHours.Day);

        long? Find(DayOfWeek day, int from) =>
            hours.Any(h => h.Day == day && h.OpensAt <= from && from < h.ClosesAt)
                ? prices.FirstOrDefault(p => p.Day == day && p.FromMinute <= from && from < p.ToMinute)?.PricePerHourMinor
                : null;
    }
}
