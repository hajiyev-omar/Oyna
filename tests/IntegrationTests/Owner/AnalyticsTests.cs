using System.Net;
using System.Text.Json;
using Championships.Contracts;
using Common.Identity;
using IntegrationTests.Matches;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;
using static IntegrationTests.Owner.OwnerHarness;

namespace IntegrationTests.Owner;

/// <summary>O-14. A day of the complex is 32 half hours (10:00 to 02:00) on each of two fields; days are counted from the first one of a test.</summary>
[Collection(PostgresCollection.Name)]
public sealed class AnalyticsTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Analytics = $"{Panel}/analytics";

    private readonly OwnerHarness _harness = new(postgres);
    private DateTimeOffset _noon;

    public async Task InitializeAsync()
    {
        await _harness.InitializeAsync();
        _noon = _harness.Now;
        await _harness.Matches.ExecuteAsync($"""
            UPDATE fields.complexes SET history_from = history_from - interval '200 days' WHERE id = '{_harness.Complex.Id}';
            UPDATE fields.fields SET created_at = created_at - interval '200 days' WHERE complex_id = '{_harness.Complex.Id}';
            """);
    }

    public async Task DisposeAsync()
    {
        var errors = _harness.Matches.Api.Errors.ToArray();
        await _harness.DisposeAsync();
        errors.ShouldBeEmpty("unexpected exceptions behind a 500");
    }

    /// <summary>In Baku.</summary>
    private DateTimeOffset At(int day, int hour = 12) => _noon.AddDays(day).AddHours(hour - 12);

    private void MoveTo(int day, int hour = 12) => _harness.Matches.Clock.SetUtcNow(At(day, hour));

    [Fact]
    public async Task Only_an_owner_should_see_them_and_only_of_their_complexes()
    {
        foreach (var who in new[] { _harness.Manager, _harness.Scanner, _harness.Admin })
        {
            (await who.GetAsync(Analytics)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        await ShouldFailAsync(
            await _harness.Stranger.GetAsync($"{Analytics}?complexId={_harness.Complex.Id}"), HttpStatusCode.NotFound, "Bookings.ComplexNotFound");
        await ShouldFailAsync(await _harness.Owner.GetAsync($"{Analytics}?days=8"), HttpStatusCode.BadRequest, "Validation.Days");

        await _harness.OwnAsync(At(1));
        (await AskAsync(7)).GetProperty("weeks").EnumerateArray().Sum(w => w.GetProperty("incomeMinor").GetInt64()).ShouldBeGreaterThanOrEqualTo(0);
        var strange = await JsonOf(await _harness.Stranger.GetAsync(Analytics));
        strange.GetProperty("weeks").EnumerateArray().Sum(w => w.GetProperty("incomeMinor").GetInt64()).ShouldBe(0);

        // An owner whose complexes are not there yet.
        var nobody = await JsonOf(await _harness.Matches.Api.ClientFor(Guid.NewGuid(), Roles.Owner).GetAsync($"{Analytics}?days=90"));
        nobody.GetProperty("exactSince").ValueKind.ShouldBe(JsonValueKind.Null);
        nobody.GetProperty("occupancyPercent").ToString().ShouldBe("""{"value":null,"before":null}""");
        nobody.GetProperty("noShows").ToString().ShouldBe("""{"percent":null,"percentBefore":null,"count":0,"players":0}""");
        nobody.GetProperty("heatMap").GetProperty("columns").GetArrayLength().ShouldBe(0);
        nobody.GetProperty("heatMap").GetProperty("rows").EnumerateArray().Select(r => TextOf(r, "day")).ShouldBe(Week);
        DateOnly.Parse(TextOf(nobody, "from")).AddDays(89).ShouldBe(DateOnly.Parse(TextOf(nobody, "to")));
    }

    [Fact]
    public async Task They_should_count_the_days_like_the_calendar_and_compare_with_as_many_days_before()
    {
        // The earlier days -3 to 3, as they were at noon of day 3.
        await OwnAsync(2, 12, hours: 4);
        await OwnAsync(3, 18, hours: 2);
        // Days 4 to 10.
        await _harness.Matches.MatchAsync(start: At(5, 18), field: _harness.Field);
        await OwnAsync(5, 25, hours: 1, _harness.SecondField);   // 01:00 in the night belongs to the evening before
        await _harness.Matches.HoldAsync(await _harness.Matches.PlayerAsync(), At(5, 20), _harness.SecondField);
        await _harness.Matches.SendAsync(
            new GameSlotRequestedV1(Guid.NewGuid(), _harness.Now, 1, Guid.NewGuid(), _harness.Field, At(6, 14), At(6, 15)));
        var cancelled = await OwnAsync(7, 12, hours: 6);
        (await CancelOwnAsync(_harness.Owner, cancelled)).EnsureSuccessStatusCode();
        await OwnAsync(10, 12, hours: 12);
        await OwnAsync(11, 12, hours: 1);   // tomorrow, only in its week
        MoveTo(3, 13);
        await OwnAsync(3, 20, hours: 4);    // later than noon
        MoveTo(4, 9);
        await JsonOf(await _harness.PostClosingAsync(_harness.Owner, At(7, 10), At(10, 2), field: _harness.SecondField));
        MoveTo(10);

        var numbers = await AskAsync(7, _harness.Complex.Id);

        (TextOf(numbers, "from"), TextOf(numbers, "to")).ShouldBe((DateOf(At(4)), DateOf(At(10))));
        TextOf(numbers, "exactSince").ShouldBe(DateOf(At(-200)));
        // 30 half hours of 7 x 64 without the 3 x 32 that were closed; 12 of 7 x 64.
        numbers.GetProperty("occupancyPercent").ToString().ShouldBe("""{"value":9,"before":3}""");
        numbers.GetProperty("expectedIncomeMinor").ToString().ShouldBe("""{"value":17000,"before":11000}""");

        var map = numbers.GetProperty("heatMap");
        map.GetProperty("columns").EnumerateArray().Select(c => $"{TextOf(c, "from")}-{TextOf(c, "to")}").ShouldBe(
            ["10:00-12:00", "12:00-14:00", "14:00-16:00", "16:00-18:00", "18:00-20:00", "20:00-22:00", "22:00-24:00", "00:00-02:00"]);
        map.GetProperty("rows").EnumerateArray().Select(r => TextOf(r, "day")).ShouldBe(Week);
        RowOf(numbers, 4).ShouldBe("0 0 0 0 0 0 0 0");
        RowOf(numbers, 5).ShouldBe("0 0 0 0 25 0 0 25");
        RowOf(numbers, 6).ShouldBe("0 0 25 0 0 0 0 0");
        RowOf(numbers, 7).ShouldBe("0 0 0 0 0 0 0 0");
        RowOf(numbers, 10).ShouldBe("0 50 50 50 50 50 50 0");

        WeeksShouldBe(numbers, 4, 10, new() { [2] = 5500, [3] = 11000, [5] = 11500, [10] = 5500, [11] = 5500 });

        // With another complex that is there since today: 14 hours of one field.
        var other = await _harness.ComplexAsync("09:00", "23:00", ("5x5", 5000));
        await _harness.Matches.ExecuteAsync($"UPDATE fields.complexes SET owner_id = '{_harness.Complex.OwnerId}' WHERE id = '{other.Id}'");
        var all = await AskAsync(7);
        all.GetProperty("occupancyPercent").ToString().ShouldBe("""{"value":8,"before":3}""");
        TextOf(all, "exactSince").ShouldBe(DateOf(At(10)));
        RowOf(all, 4).ShouldBe("- 0 0 0 0 0 0 0 0");
        RowOf(all, 10).ShouldStartWith("0 0 ");
        var alone = await AskAsync(30, other.Id);
        alone.GetProperty("occupancyPercent").ToString().ShouldBe("""{"value":0,"before":null}""");
    }

    /// <summary>The change of the user: days before the logs begin use the oldest known hours, prices and switch.</summary>
    [Fact]
    public async Task Past_days_should_keep_their_hours_prices_and_switch_and_older_ones_the_oldest_known()
    {
        await OwnAsync(2, 12, hours: 12);
        await OwnAsync(8, 12, hours: 12);
        await OwnAsync(9, 12, hours: 12);

        // The logs begin on day 10, and nothing changes until day 13.
        await _harness.Matches.ExecuteAsync(
            $"UPDATE fields.complexes SET history_from = '{At(10):O}' WHERE id = '{_harness.Complex.Id}'");
        MoveTo(13);
        var untouched = await AskAsync(7);
        await _harness.SaveAsync(("hours", Hours("12:00", "24:00")));
        await JsonOf(await _harness.PutFieldAsync(_harness.SecondField, ("isActive", false)));

        // Days 7 to 12 had 64 half hours, today has 24: 48 of 408. The days 0 to 6 are all before the logs: 24 of 448.
        var numbers = await AskAsync(7);
        TextOf(numbers, "exactSince").ShouldBe(DateOf(At(10)));
        numbers.GetProperty("occupancyPercent").ToString().ShouldBe("""{"value":12,"before":5}""");
        untouched.GetProperty("occupancyPercent").ToString().ShouldBe("""{"value":11,"before":5}""");
        RowOf(numbers, 7).ShouldBe("0 0 0 0 0 0 0 0");     // before the logs, open from 10:00 to 02:00
        RowOf(numbers, 12).ShouldBe("0 0 0 0 0 0 0 0");    // after they began, before the change
        RowOf(numbers, 13).ShouldBe("- 0 0 0 0 0 0 -");

        // Everything back on day 15, but the evening has no price any more.
        MoveTo(15);
        await _harness.SaveAsync(("hours", Hours("10:00", "02:00")));
        await JsonOf(await _harness.PutFieldAsync(_harness.SecondField, ("isActive", true)));
        foreach (var field in new[] { _harness.Field, _harness.SecondField })
        {
            await _harness.SavePricesAsync((from, price) => from is "20:00" or "00:00" ? null : price, field);
        }

        MoveTo(16);
        numbers = await AskAsync(7);
        // Day 10 to 12: 64, 13 and 14: 24, 15 and 16: 40.
        RowOf(numbers, 11).ShouldBe("0 0 0 0 0 0 0 0");
        RowOf(numbers, 14).ShouldBe("- 0 0 0 0 0 0 -");
        RowOf(numbers, 15).ShouldBe("0 0 0 0 0 - - -");
        RowOf(numbers, 16).ShouldBe("0 0 0 0 0 - - -");

        await OwnAsync(16, 12, hours: 8);
        (await AskAsync(7)).GetProperty("occupancyPercent").ToString().ShouldBe("""{"value":5,"before":11}""");   // 16 of 320, 48 of 448

        // The calendar of a past day shows the same hours.
        var calendar = await JsonOf(await _harness.GetCalendarAsync(_harness.Owner, $"?date={DateOf(At(13))}"));
        var day = calendar.GetProperty("fields")[0].GetProperty("days")[0];
        (TimeOf(day, "opensAt"), TimeOf(day, "closesAt")).ShouldBe(("12:00", "00:00"));
    }

    [Fact]
    public async Task No_shows_should_be_a_share_of_the_players_whom_staff_expected()
    {
        // Four of ten, one of ten, one that nobody scanned, one whose no-shows are not known yet.
        var early = await PlayedAsync(2, entered: 9, missed: 1);
        await PlayedAsync(8, entered: 6, missed: 4);
        await PlayedAsync(9, entered: 0, missed: 0);
        await PlayedAsync(10, entered: 5, missed: 0, hour: 10);
        MoveTo(10);

        var numbers = (await AskAsync(7)).GetProperty("noShows");
        numbers.ToString().ShouldBe("""{"percent":40,"percentBefore":10,"count":4,"players":10}""");

        // Six hours after its end the match of today is known too.
        MoveTo(10, 17);
        (await AskAsync(7)).GetProperty("noShows").ToString().ShouldBe("""{"percent":26.7,"percentBefore":10,"count":4,"players":15}""");

        // A no-show that was taken back does not count.
        await _harness.Matches.ExecuteAsync($"UPDATE access.no_shows SET voided_at = now() WHERE match_id = '{early}'");
        (await AskAsync(7)).GetProperty("noShows").GetProperty("percentBefore").GetDouble().ShouldBe(0);
    }

    private async Task<Guid> PlayedAsync(int day, int entered, int missed, int hour = 18)
    {
        var match = await _harness.Matches.MatchAsync(start: At(day, hour), field: _harness.Field);
        await _harness.Matches.ExecuteAsync($"""
            INSERT INTO access.check_ins (id, match_id, booking_id, complex_id, field_id, player_id, method, status, is_repeat, is_offline, manual_reason, staff_id, scanned_at, decided_at)
            SELECT gen_random_uuid(), '{match.Id}', '{match.BookingId}', '{_harness.Complex.Id}', '{_harness.Field}', gen_random_uuid(), 'Manual', 'Confirmed', false, false,
                   'PhoneOff', (SELECT id FROM access.staff WHERE complex_id = '{_harness.Complex.Id}' LIMIT 1), '{At(day, hour):O}', '{At(day, hour):O}'
            FROM generate_series(1, {entered});
            INSERT INTO access.no_shows (match_id, player_id, starts_at, recorded_at)
            SELECT '{match.Id}', gen_random_uuid(), '{At(day, hour):O}', '{At(day, hour + 7):O}' FROM generate_series(1, {missed});
            """);
        return match.Id;
    }

    private async Task<Guid> OwnAsync(int day, int hour, int hours, Guid? field = null) =>
        (await JsonOf(await _harness.PostOwnAsync(_harness.Owner, At(day, hour), field: field, minutes: hours * 60)))
            .GetProperty("bookings")[0].GetProperty("id").GetGuid();

    private async Task<JsonElement> AskAsync(int days, Guid? complexId = null) =>
        await JsonOf(await _harness.Owner.GetAsync($"{Analytics}?days={days}{(complexId is null ? "" : $"&complexId={complexId}")}"));

    /// <summary>The row of the weekday of a day: percents, "-" is null.</summary>
    private string RowOf(JsonElement numbers, int day)
    {
        var name = At(day).ToOffset(TimeSpan.FromHours(4)).DayOfWeek.ToString();
        var row = numbers.GetProperty("heatMap").GetProperty("rows").EnumerateArray().Single(r => TextOf(r, "day") == name);
        return string.Join(' ', row.GetProperty("percents").EnumerateArray().Select(p => p.ValueKind == JsonValueKind.Null ? "-" : p.ToString()));
    }

    /// <param name="incomes">By day.</param>
    private void WeeksShouldBe(JsonElement numbers, int first, int last, Dictionary<int, long> incomes)
    {
        var weeks = numbers.GetProperty("weeks").EnumerateArray().ToList();
        DateOnly.Parse(TextOf(weeks[0], "from")).ShouldBeLessThanOrEqualTo(DayOf(first));
        DateOnly.Parse(TextOf(weeks[^1], "to")).ShouldBeGreaterThanOrEqualTo(DayOf(last));
        weeks.Select(w => TextOf(w, "isCurrent")).ShouldBe([.. Enumerable.Repeat("False", weeks.Count - 1), "True"]);
        foreach (var week in weeks)
        {
            var (from, to) = (DateOnly.Parse(TextOf(week, "from")), DateOnly.Parse(TextOf(week, "to")));
            (from.DayOfWeek, to).ShouldBe((DayOfWeek.Monday, from.AddDays(6)));
            week.GetProperty("incomeMinor").GetInt64().ShouldBe(incomes.Where(i => DayOf(i.Key) >= from && DayOf(i.Key) <= to).Sum(i => i.Value));
        }

        DateOnly DayOf(int day) => DateOnly.Parse(DateOf(At(day)));
    }
}
