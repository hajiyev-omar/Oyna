using Fields.Domain;
using Shouldly;

namespace Fields.UnitTests;

public sealed class WorkingDaysTests
{
    // 2030-06-07 is a Friday: open to 02:00. Saturday to 24:00, closed on Sunday.
    private static readonly WorkingDays Days = new(TimeZoneInfo.FindSystemTimeZoneById(Complex.Baku),
    [
        .. Enum.GetValues<DayOfWeek>().Where(d => d is not (DayOfWeek.Saturday or DayOfWeek.Sunday)).Select(d => Open(d, 1560)),
        Open(DayOfWeek.Saturday, 1440),
    ]);

    private static OpeningHours Open(DayOfWeek day, int closes) => new() { Day = day, OpensAt = 600, ClosesAt = closes };

    private static DateTimeOffset At(int day, int hour, int minute = 0) => new(2030, 6, day, hour, minute, 0, TimeSpan.FromHours(4));

    [Fact]
    public void The_night_should_belong_to_the_day_that_opened()
    {
        Days.At(At(8, 1, 59)).ShouldBe(new DateOnly(2030, 6, 7));
        Days.At(At(8, 2)).ShouldBe(new DateOnly(2030, 6, 8));
        Days.At(At(8, 23, 59)).ShouldBe(new DateOnly(2030, 6, 8));
        Days.At(At(9, 0)).ShouldBe(new DateOnly(2030, 6, 9));
    }

    [Fact]
    public void Days_should_follow_without_gaps_and_a_closed_day_should_have_no_hours()
    {
        for (var day = 1; day < 20; day++)
        {
            Days.Of(new DateOnly(2030, 6, day)).To.ShouldBe(Days.Of(new DateOnly(2030, 6, day + 1)).From);
        }

        var friday = Days.Of(new DateOnly(2030, 6, 7));
        (friday.From, friday.To, friday.OpensAt, friday.ClosesAt).ShouldBe((At(7, 2), At(8, 2), At(7, 10), At(8, 2)));
        var sunday = Days.Of(new DateOnly(2030, 6, 9));
        (sunday.From, sunday.To, sunday.OpensAt, sunday.ClosesAt).ShouldBe((At(9, 0), At(10, 0), null, null));
    }

    [Fact]
    public void Open_half_hours_without_a_price_should_be_joined()
    {
        HourPrice Price(int from, int to) => new() { Day = DayOfWeek.Friday, FromMinute = from, ToMinute = to, PricePerHourMinor = 5000 };

        Days.NotForSale(new DateOnly(2030, 6, 7), [Price(660, 720), Price(720, 1200), Price(1260, 1440)])
            .Select(p => (p.StartsAt, p.EndsAt)).ShouldBe([(At(7, 10), At(7, 11)), (At(7, 20), At(7, 21)), (At(8, 0), At(8, 2))]);
        Days.NotForSale(new DateOnly(2030, 6, 9), []).ShouldBeEmpty();
    }
}
