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

        // Closed, or an open hour without a price: a hole in the grid is not for sale until the owner fills it.
        return Look(zone, hours, prices, startsAt, endsAt) is (true, { } price)
            ? (SlotQuoteStatus.Available, price)
            : (SlotQuoteStatus.OutsideOpeningHours, 0);
    }

    /// <summary>A period on the half hour: whether all of it is open, and its price when every hour has one.</summary>
    public static (bool IsOpen, long? PriceMinor) Look(
        TimeZoneInfo zone,
        IReadOnlyCollection<OpeningHours> hours,
        IReadOnlyCollection<HourPrice> prices,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt)
    {
        long? total = 0;
        for (var at = startsAt; at < endsAt; at = at.AddMinutes(LocalHours.Step))
        {
            var (isOpen, price) = HourAt(TimeZoneInfo.ConvertTime(at, zone).DateTime, hours, prices);
            if (!isOpen)
            {
                return (false, null);
            }

            total += price * LocalHours.Step / 60;   // whole AZN per hour, so half an hour is exact
        }

        return (true, total);
    }

    /// <summary>
    /// The day itself, or the night that began the day before: 01:00 on Saturday is 25:00 of Friday. Step by step, so a
    /// field open around the clock can be booked across midnight.
    /// </summary>
    private static (bool IsOpen, long? Price) HourAt(
        DateTime at, IReadOnlyCollection<OpeningHours> hours, IReadOnlyCollection<HourPrice> prices)
    {
        var minute = (int)at.TimeOfDay.TotalMinutes;
        var (today, yesterday) = (Find(at.DayOfWeek, minute), Find(at.AddDays(-1).DayOfWeek, minute + LocalHours.Day));
        return (today.IsOpen || yesterday.IsOpen, today.Price ?? yesterday.Price);

        (bool IsOpen, long? Price) Find(DayOfWeek day, int from) =>
            hours.Any(h => h.Day == day && h.OpensAt <= from && from < h.ClosesAt)
                ? (true, prices.FirstOrDefault(p => p.Day == day && p.FromMinute <= from && from < p.ToMinute)?.PricePerHourMinor)
                : (false, null);
    }
}
