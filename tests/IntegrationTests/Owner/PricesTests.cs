using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IntegrationTests.Matches;
using Npgsql;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;
using static IntegrationTests.Owner.OwnerHarness;

namespace IntegrationTests.Owner;

/// <summary>O-10: the grid of every field, saving it and the quick changes.</summary>
[Collection(PostgresCollection.Name)]
public sealed class PricesTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly string[] Days = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];

    private readonly OwnerHarness _harness = new(postgres);

    private string Url => $"{Panel}/complexes/{_harness.Complex.Id}/prices";

    public Task InitializeAsync() => _harness.InitializeAsync();

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    [Fact]
    public async Task The_owner_should_see_the_grids_of_all_fields_and_nobody_else()
    {
        var fields = (await GetAsync()).GetProperty("fields");

        fields.EnumerateArray().Select(f => $"{TextOf(f, "name")} {TextOf(f, "format")} {TextOf(f, "capacity")} {TextOf(f, "version")}")
            .ShouldBe(["Meydança №1 5x5 10 0", "Meydança №2 7x7 14 0"]);
        CellsOf(fields[0]).Take(4).ShouldBe(
            ["Monday 10:00-12:00 6000", "Monday 12:00-17:00 6000", "Monday 17:00-20:00 6000", "Monday 20:00-02:00 6000"]);
        fields[0].GetProperty("cells").GetArrayLength().ShouldBe(28);

        foreach (var who in new[] { _harness.Manager, _harness.Scanner, _harness.Admin })
        {
            (await who.GetAsync(Url)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await PutAsync(who, (_harness.Field, 0, Grid(5000)))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await CalculateAsync(who, "CopyToAll", Grid(5000))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        await ShouldFailAsync(await _harness.Stranger.GetAsync(Url), HttpStatusCode.NotFound, "Fields.ComplexNotFound");
        await ShouldFailAsync(await PutAsync(_harness.Stranger, (_harness.Field, 0, Grid(5000))), HttpStatusCode.NotFound, "Fields.ComplexNotFound");
        await ShouldFailAsync(await CalculateAsync(_harness.Stranger, "CopyToAll", Grid(5000)), HttpStatusCode.NotFound, "Fields.ComplexNotFound");
        await ShouldFailAsync(await PutAsync(_harness.Owner, (Guid.NewGuid(), 0, Grid(5000))), HttpStatusCode.NotFound, "Fields.FieldNotFound");
    }

    [Fact]
    public async Task New_prices_should_hold_for_new_bookings_only_and_an_hour_without_one_is_not_for_sale()
    {
        var noon = _harness.Tomorrow;
        var day = noon.ToOffset(TimeSpan.FromHours(4)).DayOfWeek.ToString();
        var match = await _harness.Matches.MatchAsync(start: noon, field: _harness.Field);

        // 7000 by night, nothing from 14:00 to 16:00, and a price that changes inside an hour.
        var grid = Grid(5000).Where(c => c.Day != day).Concat(
        [
            new Cell(day, "10:00", "14:00", 5000), new Cell(day, "14:00", "16:00", null), new Cell(day, "16:00", "20:30", 6000),
            new Cell(day, "20:30", "00:00", 7000), new Cell(day, "00:00", "02:00", 8000),
        ]).ToArray();
        var saved = (await JsonOf(await PutAsync(_harness.Owner, (_harness.Field, 0, grid)))).GetProperty("fields")[0];

        TextOf(saved, "version").ShouldBe("1");
        CellsOf(saved).Where(c => c.StartsWith(day, StringComparison.Ordinal)).ShouldBe(
        [
            $"{day} 10:00-12:00 5000", $"{day} 12:00-14:00 5000", $"{day} 14:00-16:00 ", $"{day} 16:00-17:00 6000", $"{day} 17:00-20:00 6000",
            $"{day} 20:00-20:30 6000", $"{day} 20:30-24:00 7000", $"{day} 00:00-02:00 8000",
        ]);
        TextOf(await BookingAsync(_harness.Owner, match.BookingId), "priceMinor").ShouldBe("6000");
        TextOf(await ViewAsync(match.Captain, match), "priceMinor").ShouldBe("6000");

        (await PriceAsync(1)).ShouldBe("5000");
        (await PriceAsync(8)).ShouldBe("6500");      // 20:00 to 21:00
        (await PriceAsync(13)).ShouldBe("8000");     // 01:00 in the night
        (await PriceAsync(2)).ShouldBe("Bookings.OutsideOpeningHours");
        (await PriceAsync(1.5)).ShouldBe("Bookings.OutsideOpeningHours");   // half of it

        (await JsonOf(await _harness.GetCalendarAsync(_harness.Owner, $"?date={DateOf(noon)}"))).GetProperty("fields")[0]
            .GetProperty("days")[0].GetProperty("notForSale").EnumerateArray().Select(p => $"{TimeOf(p, "startsAt")}-{TimeOf(p, "endsAt")}")
            .ShouldBe(["14:00-16:00"]);

        async Task<string> PriceAsync(double hours)
        {
            var player = await _harness.Matches.PlayerAsync();
            var response = await _harness.Matches.PostHoldAsync(player, _harness.Field, noon.AddHours(hours));
            if (!response.IsSuccessStatusCode)
            {
                return await CodeOf(response);
            }

            var hold = await JsonOf(response);
            (await player.Http.DeleteAsync($"{Holds}/{TextOf(hold, "bookingId")}")).EnsureSuccessStatusCode();
            return TextOf(hold, "priceMinor");
        }
    }

    [Fact]
    public async Task A_wrong_grid_should_change_nothing_also_when_another_field_is_right()
    {
        (string Code, Cell[] Cells)[] wrong =
        [
            ("Fields.PricesInvalid", [new Cell("Friday", "09:00", "12:00", 5000)]),
            ("Fields.PricesInvalid", [new Cell("Friday", "10:00", "12:00", 5050)]),
            ("Fields.PricesInvalid", [new Cell("Friday", "10:00", "12:00", 100_100)]),
            ("Fields.PricesInvalid", [new Cell("Friday", "10:00", "12:00", 0)]),
            ("Fields.PricesInvalid", [new Cell("Friday", "10:00", "13:00", 5000), new Cell("Friday", "12:00", "14:00", 5000)]),
            ("Fields.PricesInvalid", [new Cell("friday", "10:00", "13:00", 5000)]),
            ("Fields.PricesInvalid", [new Cell("5", "10:00", "13:00", 5000)]),
            ("Fields.PricesInvalid", [new Cell("Friday", "10:10", "13:00", 5000)]),
            ("Fields.NoPrices", []),
            ("Fields.NoPrices", [new Cell("Friday", "10:00", "13:00", null)]),
        ];
        foreach (var (code, cells) in wrong)
        {
            await ShouldFailAsync(
                await PutAsync(_harness.Owner, (_harness.SecondField, 0, Grid(5000)), (_harness.Field, 0, cells)), HttpStatusCode.BadRequest, code);
        }

        (await PutAsync(_harness.Owner)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await PutAsync(_harness.Owner, (_harness.Field, 0, Grid(5000)), (_harness.Field, 0, Grid(6000)))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await _harness.Owner.PutAsJsonAsync(Url, new { fields = new object?[] { new { fieldId = _harness.Field, version = 0 } } })).StatusCode
            .ShouldBe(HttpStatusCode.BadRequest);
        (await _harness.Owner.PutAsJsonAsync(Url, new { fields = new[] { new { fieldId = _harness.Field, version = 0, cells = new object?[] { null } } } }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await GetAsync()).GetProperty("fields").EnumerateArray().Select(f => TextOf(f, "version")).ShouldBe(["0", "0"]);
        _harness.Matches.Api.Errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task Of_two_forms_the_second_should_not_overwrite_the_first()
    {
        var answers = await Task.WhenAll(new long[] { 4000, 5000, 7000, 8000 }
            .Select(price => PutAsync(_harness.Owner, (_harness.Field, 0, Grid(price)), (_harness.SecondField, 0, Grid(price)))));
        (await Task.WhenAll(answers.Select(CodeOf))).Order().ShouldBe(["Fields.PricesChanged", "Fields.PricesChanged", "Fields.PricesChanged", "OK"]);

        var winner = new long[] { 4000, 5000, 7000, 8000 }[Array.FindIndex(answers, a => a.IsSuccessStatusCode)];
        var fields = (await GetAsync()).GetProperty("fields").EnumerateArray().ToList();
        fields.SelectMany(CellsOf).ShouldAllBe(c => c.EndsWith($" {winner}", StringComparison.Ordinal));

        // The answer was lost and the form sends it again: nothing to do, no second line.
        (await PutAsync(_harness.Owner, (_harness.Field, 0, Grid(winner)))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await _harness.CountAsync($"fields.price_changes WHERE field_id = '{_harness.Field}'")).ShouldBe(1);
        (await _harness.Matches.ScalarAsync<string>(
                $"SELECT concat_ws(' ', changed_by, before -> 0 ->> 'pricePerHourMinor', after -> 0 ->> 'pricePerHourMinor') FROM fields.price_changes WHERE field_id = '{_harness.Field}'"))
            .ShouldBe($"{_harness.Complex.OwnerId} 6000 {winner}");
        foreach (var sql in new[] { "UPDATE fields.price_changes SET at = now()", "DELETE FROM fields.price_changes", "TRUNCATE fields.price_changes" })
        {
            (await Should.ThrowAsync<PostgresException>(() => _harness.Matches.ExecuteAsync(sql))).SqlState.ShouldBe("23001");
        }
    }

    [Fact]
    public async Task Quick_changes_should_answer_for_the_form_and_save_nothing()
    {
        var weekend = (await JsonOf(await CalculateAsync(_harness.Owner, "WeekendPlus10", Grid(5500)))).GetProperty("fields");
        weekend.EnumerateArray().Select(f => TextOf(f, "fieldId")).ShouldBe([_harness.Field.ToString()]);
        CellsOf(weekend[0]).ShouldBe(Days.Select(d => $"{d} 10:00-02:00 {(d is "Saturday" or "Sunday" ? 6100 : 5500)}"));

        var copied = (await JsonOf(await CalculateAsync(_harness.Owner, "CopyToAll", Grid(5500)))).GetProperty("fields");
        copied.EnumerateArray().Select(f => TextOf(f, "fieldId")).ShouldBe([_harness.SecondField.ToString()]);
        CellsOf(copied[0]).ShouldAllBe(c => c.EndsWith(" 5500", StringComparison.Ordinal));

        await ShouldFailAsync(
            await CalculateAsync(_harness.Owner, "CopyToAll", [new Cell("Friday", "08:00", "12:00", 5000)]), HttpStatusCode.BadRequest, "Fields.PricesInvalid");
        (await CalculateAsync(_harness.Owner, "Halve", Grid(5000))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CalculateAsync(_harness.Owner, "CopyToAll", null)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await GetAsync()).GetProperty("fields").EnumerateArray().Select(f => TextOf(f, "version")).ShouldBe(["0", "0"]);
    }

    private sealed record Cell(string Day, string From, string To, long? PricePerHourMinor);

    private static Cell[] Grid(long price) => [.. Days.Select(d => new Cell(d, "10:00", "02:00", price))];

    private async Task<JsonElement> GetAsync() => await JsonOf(await _harness.Owner.GetAsync(Url));

    private Task<HttpResponseMessage> PutAsync(HttpClient who, params (Guid Field, int Version, Cell[] Cells)[] fields) =>
        who.PutAsJsonAsync(Url, new { fields = fields.Select(f => new { fieldId = f.Field, version = f.Version, cells = f.Cells }) });

    private Task<HttpResponseMessage> CalculateAsync(HttpClient who, string change, Cell[]? cells) =>
        who.PostAsJsonAsync($"{Url}/calculate", new { fieldId = _harness.Field, change, cells });

    private static IEnumerable<string> CellsOf(JsonElement field) => field.GetProperty("cells").EnumerateArray()
        .Select(c => $"{TextOf(c, "day")} {TextOf(c, "from")}-{TextOf(c, "to")} {TextOf(c, "pricePerHourMinor")}");
}
