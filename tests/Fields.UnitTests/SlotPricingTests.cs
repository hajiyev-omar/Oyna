using Fields.Contracts;
using Fields.Domain;
using Shouldly;

namespace Fields.UnitTests;

public sealed class SlotPricingTests
{
    private static readonly TimeZoneInfo Baku = TimeZoneInfo.FindSystemTimeZoneById(Complex.Baku);
    private static readonly Guid Id = Guid.NewGuid();

    // 2030-06-07 is a Friday.
    private static DateTimeOffset At(int day, int hour, int minute = 0) =>
        new(2030, 6, day, hour, minute, 0, TimeSpan.FromHours(4));

    private static List<OpeningHours> EveryDay(int opens, int closes) =>
        [.. Enum.GetValues<DayOfWeek>().Select(d => new OpeningHours { ComplexId = Id, Day = d, OpensAt = opens, ClosesAt = closes })];

    private static HourPrice Price(DayOfWeek day, int from, int to, long price) =>
        new() { FieldId = Id, Day = day, FromMinute = from, ToMinute = to, PricePerHourMinor = price };

    private static List<HourPrice> OnePrice(int from, int to, long price) =>
        [.. Enum.GetValues<DayOfWeek>().Select(d => Price(d, from, to, price))];

    private static (SlotQuoteStatus, long) Quote(
        List<OpeningHours> hours, List<HourPrice> prices, DateTimeOffset start, DateTimeOffset end) =>
        SlotPricing.Quote(Baku, hours, prices, start, end);

    [Fact]
    public void The_first_and_the_last_hour_should_be_open_and_the_ones_around_them_not()
    {
        var hours = EveryDay(480, 1380);
        var prices = OnePrice(480, 1380, 6000);

        Quote(hours, prices, At(7, 8), At(7, 9)).ShouldBe((SlotQuoteStatus.Available, 6000));
        Quote(hours, prices, At(7, 22), At(7, 23)).ShouldBe((SlotQuoteStatus.Available, 6000));
        Quote(hours, prices, At(7, 7, 30), At(7, 8, 30)).ShouldBe((SlotQuoteStatus.OutsideOpeningHours, 0));
        Quote(hours, prices, At(7, 22, 30), At(7, 23, 30)).ShouldBe((SlotQuoteStatus.OutsideOpeningHours, 0));
    }

    [Fact]
    public void Hours_should_be_local_whatever_offset_the_client_sends()
    {
        var utc = At(7, 8).ToUniversalTime();
        Quote(EveryDay(480, 1380), OnePrice(480, 1380, 6000), utc, utc.AddHours(1)).ShouldBe((SlotQuoteStatus.Available, 6000));
    }

    [Fact]
    public void A_period_across_two_prices_should_add_them_up_by_half_hours()
    {
        List<HourPrice> prices = [Price(DayOfWeek.Friday, 480, 1080, 5500), Price(DayOfWeek.Friday, 1080, 1380, 8000)];

        Quote(EveryDay(480, 1380), prices, At(7, 17, 30), At(7, 19)).ShouldBe((SlotQuoteStatus.Available, 2750 + 8000));
    }

    [Fact]
    public void A_hole_in_the_price_grid_should_not_be_for_sale()
    {
        List<HourPrice> prices = [Price(DayOfWeek.Friday, 480, 600, 5500), Price(DayOfWeek.Friday, 660, 1380, 5500)];

        Quote(EveryDay(480, 1380), prices, At(7, 9, 30), At(7, 11, 30)).ShouldBe((SlotQuoteStatus.OutsideOpeningHours, 0));
    }

    [Fact]
    public void The_night_should_belong_to_the_day_that_opened()
    {
        // Only Friday works, 20:00 to 02:00 of Saturday.
        List<OpeningHours> hours = [new() { ComplexId = Id, Day = DayOfWeek.Friday, OpensAt = 1200, ClosesAt = 1560 }];
        List<HourPrice> prices = [Price(DayOfWeek.Friday, 1200, 1560, 7000)];

        Quote(hours, prices, At(7, 23, 30), At(8, 0, 30)).ShouldBe((SlotQuoteStatus.Available, 7000));
        Quote(hours, prices, At(8, 1), At(8, 2)).ShouldBe((SlotQuoteStatus.Available, 7000));
        Quote(hours, prices, At(8, 1, 30), At(8, 2, 30)).ShouldBe((SlotQuoteStatus.OutsideOpeningHours, 0));
        Quote(hours, prices, At(7, 1), At(7, 2)).ShouldBe((SlotQuoteStatus.OutsideOpeningHours, 0));
    }

    [Fact]
    public void A_field_open_around_the_clock_should_be_bookable_across_midnight()
    {
        Quote(EveryDay(0, 1440), OnePrice(0, 1440, 6000), At(7, 23), At(8, 1)).ShouldBe((SlotQuoteStatus.Available, 12000));
    }

    [Theory]
    [InlineData(10, 15, 60)]
    [InlineData(10, 0, 30)]
    [InlineData(10, 0, 75)]
    [InlineData(10, 0, 0)]
    [InlineData(10, 0, 1500)]
    public void Periods_off_the_half_hour_too_short_or_too_long_should_be_invalid(int hour, int minute, int length)
    {
        var start = At(7, hour, minute);
        Quote(EveryDay(0, 1440), OnePrice(0, 1440, 6000), start, start.AddMinutes(length)).ShouldBe((SlotQuoteStatus.InvalidPeriod, 0));
    }

    [Theory]
    [InlineData("08:00", "24:00", 480, 1440)]
    [InlineData("08:00", "00:00", 480, 1440)]
    [InlineData("10:00", "02:00", 600, 1560)]
    [InlineData("10:00", "06:00", 600, 1800)]
    [InlineData("00:00", "24:00", 0, 1440)]
    public void Opening_hours_should_reach_into_the_next_day(string opens, string closes, int from, int to) =>
        LocalHours.ParseRange(opens, closes).ShouldBe((from, to));

    [Theory]
    [InlineData("10:00", "06:30")]
    [InlineData("10:00", "09:00")]
    [InlineData("24:00", "02:00")]
    [InlineData("10:15", "20:00")]
    [InlineData("8:00", "20:00")]
    [InlineData("10:00", null)]
    [InlineData("25:00", "26:00")]
    public void Wrong_opening_hours_should_be_refused(string? opens, string? closes) =>
        LocalHours.ParseRange(opens, closes).ShouldBeNull();

    [Theory]
    [InlineData(480, "08:00")]
    [InlineData(1440, "24:00")]
    [InlineData(1560, "02:00")]
    public void Minutes_should_be_shown_as_clock_time(int minutes, string text) => LocalHours.Format(minutes).ShouldBe(text);
}
