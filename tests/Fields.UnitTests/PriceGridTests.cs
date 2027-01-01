using Fields.Domain;
using Shouldly;

namespace Fields.UnitTests;

public sealed class PriceGridTests
{
    private static readonly Guid Id = Guid.NewGuid();

    /// <summary>10:00 to 02:00, on Sunday 12:00 to 24:00, closed on Monday.</summary>
    private static readonly List<OpeningHours> Hours =
    [
        .. Enum.GetValues<DayOfWeek>().Where(d => d is not (DayOfWeek.Sunday or DayOfWeek.Monday)).Select(d => Open(d, 600, 1560)),
        Open(DayOfWeek.Sunday, 720, 1440),
    ];

    private static OpeningHours Open(DayOfWeek day, int opens, int closes) => new() { ComplexId = Id, Day = day, OpensAt = opens, ClosesAt = closes };

    private static HourPrice Price(DayOfWeek day, int from, int to, long price) =>
        new() { FieldId = Id, Day = day, FromMinute = from, ToMinute = to, PricePerHourMinor = price };

    private static PriceCell Cell(DayOfWeek day, int from, int to, long? price) => new(day, from, to, price);

    [Fact]
    public void All_days_should_have_the_same_columns_cut_where_a_price_or_the_hours_change()
    {
        var table = PriceGrid.Table(Hours, [Price(DayOfWeek.Friday, 600, 1110, 4000), Price(DayOfWeek.Friday, 1110, 1560, 7000)]);

        // 12:00, 17:00 and 20:00 of the screen, 18:30 of Friday, 24:00 of Sunday.
        int[] cuts = [600, 720, 1020, 1110, 1200, 1440, 1560];
        table.Count.ShouldBe(7 * 6);
        foreach (var day in table.Chunk(6))
        {
            day.Select(c => c.Cell.FromMinute).ShouldBe(cuts[..6]);
            day.Select(c => c.Cell.ToMinute).ShouldBe(cuts[1..]);
        }

        table[0].Cell.Day.ShouldBe(DayOfWeek.Monday);
        table.Take(6).ShouldAllBe(c => !c.IsOpen && c.Cell.PricePerHourMinor == null);
        table.Skip(4 * 6).Take(6).Select(c => c.Cell.PricePerHourMinor).ShouldBe([4000, 4000, 4000, 7000, 7000, 7000]);
        table.Skip(6 * 6).Select(c => c.IsOpen).ShouldBe([false, true, true, true, true, false]);
        PriceGrid.Table([], []).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("10:00", "12:00", 600, 720)]
    [InlineData("20:00", "24:00", 1200, 1440)]
    [InlineData("23:00", "02:00", 1380, 1560)]
    [InlineData("00:00", "02:00", 1440, 1560)]
    [InlineData("01:00", "01:30", 1500, 1530)]
    public void A_time_before_the_opening_should_be_the_night_after(string from, string to, int expectedFrom, int expectedTo) =>
        PriceGrid.ParseTime(Hours, DayOfWeek.Friday, from, to).ShouldBe((expectedFrom, expectedTo));

    [Theory]
    [InlineData("10:15", "12:00")]
    [InlineData("24:00", "02:00")]
    [InlineData("10:00", null)]
    [InlineData("noon", "13:00")]
    public void What_is_no_time_should_not_be_one(string? from, string? to) =>
        PriceGrid.ParseTime(Hours, DayOfWeek.Friday, from, to).ShouldBeNull();

    [Fact]
    public void A_grid_should_be_inside_the_open_hours_without_overlaps_in_whole_azn()
    {
        IsValid(Cell(DayOfWeek.Friday, 600, 720, 100), Cell(DayOfWeek.Friday, 720, 1560, 100_000), Cell(DayOfWeek.Saturday, 600, 720, null))
            .ShouldBeTrue();

        IsValid(Cell(DayOfWeek.Friday, 570, 720, 5000)).ShouldBeFalse();
        IsValid(Cell(DayOfWeek.Friday, 1500, 1590, 5000)).ShouldBeFalse();
        IsValid(Cell(DayOfWeek.Monday, 600, 720, 5000)).ShouldBeFalse();
        IsValid(Cell(DayOfWeek.Friday, 600, 720, 5000), Cell(DayOfWeek.Friday, 690, 780, 5000)).ShouldBeFalse();
        IsValid(Cell(DayOfWeek.Friday, 600, 720, 5000), Cell(DayOfWeek.Friday, 600, 720, null)).ShouldBeFalse();
        foreach (var price in new long[] { 0, -100, 50, 5050, 100_100, long.MaxValue, long.MinValue })
        {
            IsValid(Cell(DayOfWeek.Friday, 600, 720, price)).ShouldBeFalse($"{price}");
        }

        static bool IsValid(params PriceCell[] cells) => PriceGrid.IsValid(Hours, cells);
    }

    [Fact]
    public void Equal_neighbours_should_be_joined_and_holes_kept()
    {
        var prices = PriceGrid.ToPrices(Id,
        [
            Cell(DayOfWeek.Friday, 1020, 1200, 6000), Cell(DayOfWeek.Friday, 600, 720, 5000), Cell(DayOfWeek.Friday, 720, 1020, 5000),
            Cell(DayOfWeek.Friday, 1200, 1440, null), Cell(DayOfWeek.Friday, 1440, 1560, 6000), Cell(DayOfWeek.Saturday, 600, 720, 5000),
        ]);

        prices.Select(p => (p.Day, p.FromMinute, p.ToMinute, p.PricePerHourMinor)).ShouldBe(
        [
            (DayOfWeek.Friday, 600, 1020, 5000), (DayOfWeek.Friday, 1020, 1200, 6000), (DayOfWeek.Friday, 1440, 1560, 6000),
            (DayOfWeek.Saturday, 600, 720, 5000),
        ]);
        PriceGrid.AreSame(prices, [.. prices.Reverse()]).ShouldBeTrue();
        PriceGrid.AreSame(prices, [.. prices.Skip(1)]).ShouldBeFalse();
    }

    [Fact]
    public void Prices_of_closed_hours_should_be_kept_apart_and_come_back_with_the_hours()
    {
        HourPrice[] all =
        [
            Price(DayOfWeek.Monday, 600, 1440, 3000), Price(DayOfWeek.Friday, 540, 720, 4000), Price(DayOfWeek.Friday, 720, 1620, 5000),
            Price(DayOfWeek.Saturday, 480, 600, 6000), Price(DayOfWeek.Sunday, 600, 1560, 7000),
        ];

        var (open, kept) = (PriceGrid.InHours(Hours, all), PriceGrid.OutsideHours(Hours, all));

        Texts(open).ShouldBe(["Friday 600-720 4000", "Friday 720-1560 5000", "Sunday 720-1440 7000"]);
        Texts(kept).ShouldBe(
        [
            "Monday 600-1440 3000", "Friday 540-600 4000", "Friday 1560-1620 5000", "Saturday 480-600 6000", "Sunday 600-720 7000",
            "Sunday 1440-1560 7000",
        ]);
        PriceGrid.AreSame([.. open, .. kept], all).ShouldBeTrue();
        PriceGrid.HasHoles(Hours, all).ShouldBeTrue();   // Tuesday
        PriceGrid.HasHoles([Open(DayOfWeek.Friday, 600, 1560)], all).ShouldBeFalse();

        static IEnumerable<string> Texts(IEnumerable<HourPrice> prices) =>
            prices.Select(p => $"{p.Day} {p.FromMinute}-{p.ToMinute} {p.PricePerHourMinor}");
    }

    [Fact]
    public void Ten_percent_should_change_only_the_weekend_in_whole_azn()
    {
        PriceCell[] cells =
        [
            Cell(DayOfWeek.Friday, 600, 720, 5000), Cell(DayOfWeek.Saturday, 600, 720, 5500), Cell(DayOfWeek.Sunday, 720, 780, 6000),
            Cell(DayOfWeek.Sunday, 780, 840, null), Cell(DayOfWeek.Sunday, 840, 900, 95_000), Cell(DayOfWeek.Sunday, 900, 960, 100),
        ];

        PriceGrid.WeekendPlus10(cells).Select(c => c.PricePerHourMinor).ShouldBe([5000, 6100, 6600, null, 100_000, 100]);
    }
}
