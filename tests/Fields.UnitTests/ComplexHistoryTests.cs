using Fields.Domain;
using Shouldly;

namespace Fields.UnitTests;

public sealed class ComplexHistoryTests
{
    private static readonly DateTimeOffset Created = At(1, 12);

    /// <summary>Open from 10:00 to 24:00, one field for 50 AZN, made on June 1.</summary>
    private readonly Complex _complex = Complex.Create(Guid.NewGuid(), Guid.NewGuid(), null, new ApplicationForm(
        "Test MMC", "1400000001", "Test", "Arena", "Küç. 1", "Yasamal", 40.4, 49.8, [], "10:00", "24:00",
        [new FieldForm("№1", "5x5", "Parquet", true, 40, 20, 5000)]), Created);

    private Field Field => _complex.Fields[0];

    private static DateTimeOffset At(int day, int hour, int minute = 0) => new(2030, 6, day, hour, minute, 0, TimeSpan.FromHours(4));

    private static DateOnly Day(int day) => new(2030, 6, day);

    [Fact]
    public void Without_lines_every_day_should_be_as_it_is_now()
    {
        var history = new ComplexHistory(_complex, [], []);

        history.ExactSince.ShouldBe(Day(1));
        ClosesOn(history, 1).ShouldBe(1440);
        ClosesOn(history, 25).ShouldBe(1440);
        history.IsForSaleOn(Field, Day(1)).ShouldBeTrue();
        history.IsForSaleOn(Field, new DateOnly(2030, 5, 31)).ShouldBeFalse();   // it was not there yet
    }

    [Fact]
    public void Days_before_the_first_line_should_have_the_oldest_known_hours_and_later_ones_those_of_the_day()
    {
        var history = new ComplexHistory(_complex,
        [
            Hours(3, At(20, 23, 30), 1320, 1440),
            Hours(1, At(10, 0, 0), 1560, 1380),
            Hours(2, At(10, 18), 1380, 1320),      // the last one of a day counts for it
        ], []);

        ClosesOn(history, 2).ShouldBe(1560);
        ClosesOn(history, 9).ShouldBe(1560);
        ClosesOn(history, 10).ShouldBe(1320);
        ClosesOn(history, 19).ShouldBe(1320);
        ClosesOn(history, 20).ShouldBe(1440);

        // The night of the 9th still belongs to it, though the 10th closes earlier.
        history.Days.At(At(10, 1, 30)).ShouldBe(Day(9));
        history.Days.At(At(11, 1, 30)).ShouldBe(Day(11));
        history.Days.Of(Day(9)).ClosesAt.ShouldBe(At(10, 2));
        history.Days.Of(Day(10)).From.ShouldBe(At(10, 2));
    }

    [Fact]
    public void Switches_and_prices_should_be_those_of_the_day()
    {
        var other = Field.Create(Guid.NewGuid(), _complex.Id, 1, Field.Look, At(5, 9));
        _complex.Fields.Add(other);
        var history = new ComplexHistory(_complex,
            [Switch(1, At(7, 12), isOn: false), Switch(2, At(9, 12), isOn: true)],
            [
                Prices(1, At(6, 12), """[{"day":"Friday","from":"10:00","to":"24:00","pricePerHourMinor":3000}]""", 3000, 4000),
                Prices(2, At(8, 12), null, 4000, 5000),
            ]);

        Enumerable.Range(5, 6).Select(d => history.IsForSaleOn(Field, Day(d))).ShouldBe([true, true, false, false, true, true]);
        Enumerable.Range(3, 4).Select(d => history.IsForSaleOn(other, Day(d))).ShouldBe([false, false, true, true]);

        // The first line was written before minutes were in the log.
        PriceOn(1).ShouldBe((600, 1440, 3000));
        PriceOn(6).ShouldBe((600, 1440, 4000));
        PriceOn(7).ShouldBe((600, 1440, 4000));
        PriceOn(8).ShouldBe((600, 1440, 5000));
        PriceOn(30).ShouldBe((600, 1440, 5000));

        (int, int, long) PriceOn(int day)
        {
            var price = history.PricesOn(Field, Day(day)).Single(p => p.Day == DayOfWeek.Friday);
            return (price.FromMinute, price.ToMinute, price.PricePerHourMinor);
        }
    }

    [Fact]
    public void A_night_in_the_log_should_stay_a_night()
    {
        HourPrice[] prices = [new() { Day = DayOfWeek.Friday, FromMinute = 1440, ToMinute = 1560, PricePerHourMinor = 5000 }];

        var json = HistoryLog.Of(prices);

        json.ShouldBe("""[{"day":"Friday","from":"00:00","to":"02:00","pricePerHourMinor":5000,"fromMinute":1440,"toMinute":1560}]""");
        var read = HistoryLog.ToPrices(Field.Id, json, []).ShouldHaveSingleItem();
        (read.FromMinute, read.ToMinute).ShouldBe((1440, 1560));
    }

    private static int ClosesOn(ComplexHistory history, int day) =>
        history.HoursOn(Day(day)).First(h => h.Day == Day(day).DayOfWeek).ClosesAt;

    private OwnerAction Hours(long number, DateTimeOffset at, int before, int after) => new()
    {
        Number = number, Action = OwnerActionType.HoursChanged, ComplexId = _complex.Id, At = at, Before = Log(before), After = Log(after),
    };

    private string Log(int closes) => HistoryLog.Of(_complex.Hours.Select(h => new OpeningHours { Day = h.Day, OpensAt = 600, ClosesAt = closes }));

    private OwnerAction Switch(long number, DateTimeOffset at, bool isOn) => new()
    {
        Number = number, Action = isOn ? OwnerActionType.FieldSwitchedOn : OwnerActionType.FieldSwitchedOff, ComplexId = _complex.Id,
        FieldId = Field.Id, At = at,
    };

    private PriceChange Prices(long number, DateTimeOffset at, string? beforeJson, long before, long after) => new()
    {
        Number = number, FieldId = Field.Id, At = at, Before = beforeJson ?? PriceLog(before), After = PriceLog(after),
    };

    private static string PriceLog(long price) => HistoryLog.Of(
        [new HourPrice { Day = DayOfWeek.Friday, FromMinute = 600, ToMinute = 1440, PricePerHourMinor = price }]);
}
