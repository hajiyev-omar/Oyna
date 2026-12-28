using Bookings.Contracts;
using Fields.Contracts;
using Fields.Domain;
using Fields.Features;
using Shouldly;

namespace Fields.UnitTests;

public sealed class FreeHoursTests
{
    private static readonly TimeZoneInfo Baku = TimeZoneInfo.FindSystemTimeZoneById(Complex.Baku);
    private static readonly Guid Id = Guid.NewGuid();
    private static readonly DateOnly Friday = new(2030, 6, 7);
    private static readonly DateTimeOffset LongAgo = At(1, 0);

    private static DateTimeOffset At(int day, int hour, int minute = 0) =>
        new(2030, 6, day, hour, minute, 0, TimeSpan.FromHours(4));

    private static OpeningHours Open(DayOfWeek day, int opens, int closes) =>
        new() { ComplexId = Id, Day = day, OpensAt = opens, ClosesAt = closes };

    private static HourPrice Price(DayOfWeek day, int from, int to, long price = 6000) =>
        new() { FieldId = Id, Day = day, FromMinute = from, ToMinute = to, PricePerHourMinor = price };

    private static List<HourStart> FridayOnly(int opens, int closes, DateTimeOffset? earliest = null) => FreeHours.Starts(
        Baku, [Open(DayOfWeek.Friday, opens, closes)], [Price(DayOfWeek.Friday, opens, closes)], Friday, earliest ?? LongAgo);

    private static string[] Times(IEnumerable<HourStart> starts) => [.. starts.Select(s => s.Time)];

    [Fact]
    public void The_last_start_should_leave_an_hour_before_closing() =>
        Times(FridayOnly(1200, 1320)).ShouldBe(["20:00", "20:30", "21:00"]);

    [Fact]
    public void Hours_after_midnight_should_belong_to_the_day_that_opened()
    {
        var starts = FridayOnly(1380, 1560);   // 23:00 to 02:00

        Times(starts).ShouldBe(["23:00", "23:30", "00:00", "00:30", "01:00"]);
        starts[^1].StartsAt.ShouldBe(At(8, 1));
        FreeHours.Starts(
            Baku, [Open(DayOfWeek.Friday, 1380, 1560)], [Price(DayOfWeek.Friday, 1380, 1560)], Friday.AddDays(1), LongAgo)
            .ShouldBeEmpty();
    }

    [Fact]
    public void Around_the_clock_the_last_start_should_reach_into_the_next_day()
    {
        var days = Enum.GetValues<DayOfWeek>();

        var starts = FreeHours.Starts(
            Baku, [.. days.Select(d => Open(d, 0, 1440))], [.. days.Select(d => Price(d, 0, 1440))], Friday, LongAgo);

        starts.Count.ShouldBe(48);
        (starts[0].Time, starts[^1].Time).ShouldBe(("00:00", "23:30"));
    }

    [Fact]
    public void A_start_exactly_at_the_lead_time_should_stay_and_an_earlier_one_go()
    {
        Times(FridayOnly(1200, 1320, At(7, 20, 30))).ShouldBe(["20:30", "21:00"]);
        Times(FridayOnly(1200, 1320, At(7, 20, 30).AddTicks(1))).ShouldBe(["21:00"]);
    }

    // 8 April + 60 days is Friday 7 June: the last working day.
    [Theory]
    [InlineData(7, 23, 1380, 1560, false)]
    [InlineData(8, 1, 1380, 1560, false)]    // the night of Friday
    [InlineData(8, 2, 1380, 1560, true)]     // Friday is closed: this start would be Saturday's
    [InlineData(8, 0, 0, 1440, true)]        // around the clock, midnight begins Saturday
    [InlineData(9, 1, 1380, 1560, true)]
    public void The_hold_should_end_with_the_last_working_day_and_its_night(int day, int hour, int opens, int closes, bool tooFar)
    {
        OpeningHours[] hours = [.. Enum.GetValues<DayOfWeek>().Select(d => Open(d, opens, closes))];
        DateTimeOffset[] sameDay = [At(7, 0).AddDays(-60), At(7, 0).AddDays(-59).AddTicks(-1)];

        sameDay.ShouldAllBe(now => FreeHours.IsTooFarAhead(Baku, hours, At(day, hour).ToUniversalTime(), now.ToUniversalTime()) == tooFar);
    }

    [Fact]
    public void A_hole_in_the_price_grid_should_have_no_starts_and_a_price_change_should_be_split()
    {
        var starts = FreeHours.Starts(
            Baku,
            [Open(DayOfWeek.Friday, 600, 840)],
            [Price(DayOfWeek.Friday, 600, 660), Price(DayOfWeek.Friday, 720, 780, 5000), Price(DayOfWeek.Friday, 780, 840, 7000)],
            Friday,
            LongAgo);

        starts.Select(s => (s.Time, s.PriceMinor)).ShouldBe([("10:00", 6000), ("12:00", 5000), ("12:30", 6000), ("13:00", 7000)]);
    }

    [Fact]
    public void A_booking_should_take_every_start_whose_hour_it_touches()
    {
        BusyPeriod[] busy = [new(Id, At(7, 20, 30), At(7, 22))];

        Times(FridayOnly(1080, 1440).Where(s => s.IsFree(busy))).ShouldBe(["18:00", "18:30", "19:00", "19:30", "22:00", "22:30", "23:00"]);
    }

    // ---- the filter ----

    [Theory]
    [InlineData("18:00", "23:00", 1080, true)]
    [InlineData("18:00", "23:00", 1320, true)]
    [InlineData("18:00", "23:00", 1350, false)]
    [InlineData("18:00", "23:00", 1050, false)]
    [InlineData("22:00", "02:00", 1500, true)]    // 01:00
    [InlineData("22:00", "02:00", 1530, false)]
    [InlineData("00:00", "02:00", 1440, true)]    // the night after the day
    [InlineData("00:00", "02:00", 0, true)]
    public void The_hour_should_fit_the_window(string from, string to, int minute, bool fits) =>
        Parse(new() { Date = "2030-06-07", From = from, To = to }).Value
            .MatchesTime(new HourStart(minute, LongAgo, "", 0)).ShouldBe(fits);

    [Fact]
    public void The_date_should_be_from_yesterday_to_60_days_ahead_in_Baku()
    {
        // 23:00 UTC on the 6th is already the 7th in Baku.
        var now = new DateTimeOffset(2030, 6, 6, 23, 0, 0, TimeSpan.Zero);
        FieldFilter.ParseDate("2030-06-05", now).IsFailure.ShouldBeTrue();
        FieldFilter.ParseDate("2030-06-06", now).IsSuccess.ShouldBeTrue();
        FieldFilter.ParseDate("2030-08-06", now).IsSuccess.ShouldBeTrue();
        FieldFilter.ParseDate("2030-08-07", now).IsFailure.ShouldBeTrue();
    }

    private static SharedKernel.Result<FieldFilter> Parse(FieldFilterRequest request) => FieldFilter.Parse(request, At(7, 12));
}
