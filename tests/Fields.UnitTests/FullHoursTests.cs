using Bookings.Contracts;
using Fields.Contracts;
using Fields.Domain;
using Shouldly;

namespace Fields.UnitTests;

public sealed class FullHoursTests
{
    private static readonly TimeZoneInfo Baku = TimeZoneInfo.FindSystemTimeZoneById(Complex.Baku);
    private static readonly DateOnly Friday = new(2030, 6, 7);
    private static readonly DateTimeOffset LongAgo = At(1, 0);

    private static DateTimeOffset At(int day, int hour, int minute = 0) => new(2030, 6, day, hour, minute, 0, TimeSpan.FromHours(4));

    private static BusyPeriod Busy(DateTimeOffset from, DateTimeOffset to) => new(Guid.NewGuid(), from, to);

    private static (DateOnly, DateTimeOffset, DateTimeOffset)[] Of(DateTimeOffset now, params BusyPeriod[][] fields) =>
        [.. Periods(now, fields).Select(p => (p.Day, p.StartsAt, p.EndsAt))];

    private static IReadOnlyList<FullPeriod> Periods(DateTimeOffset now, BusyPeriod[][] fields) => FullHours.Of(
        Baku,
        [.. new[] { DayOfWeek.Friday, DayOfWeek.Saturday }.Select(d => new OpeningHours { Day = d, OpensAt = 600, ClosesAt = 1560 })],   // to 02:00
        fields, Friday, Friday.AddDays(6), now);

    [Fact]
    public void Bookings_one_after_another_should_make_one_period() =>
        Of(LongAgo, [Busy(At(7, 18), At(7, 20)), Busy(At(7, 20), At(7, 21, 30))]).ShouldBe([(Friday, At(7, 18), At(7, 21, 30))]);

    [Fact]
    public void Only_the_time_when_every_field_is_taken_should_count()
    {
        Of(LongAgo, [Busy(At(7, 18), At(7, 21))], [Busy(At(7, 19), At(7, 22))]).ShouldBe([(Friday, At(7, 19), At(7, 21))]);
        Of(LongAgo, [Busy(At(7, 18), At(7, 21))], []).ShouldBeEmpty();
        Of(LongAgo).ShouldBeEmpty();
    }

    [Fact]
    public void Half_an_hour_should_be_left_out() =>
        Of(LongAgo, [Busy(At(7, 18), At(7, 20))], [Busy(At(7, 19, 30), At(7, 21))]).ShouldBeEmpty();

    [Fact]
    public void The_night_should_belong_to_the_day_that_opened_and_end_with_it() =>
        Of(LongAgo, [Busy(At(8, 0), At(8, 4))]).ShouldBe([(Friday, At(8, 0), At(8, 2))]);

    [Fact]
    public void The_past_and_closed_days_should_not_count()
    {
        Of(At(7, 19), [Busy(At(7, 18), At(7, 21))]).ShouldBe([(Friday, At(7, 19), At(7, 21))]);
        Of(LongAgo, [Busy(At(9, 12), At(9, 20))]).ShouldBeEmpty();   // Sunday
    }
}
