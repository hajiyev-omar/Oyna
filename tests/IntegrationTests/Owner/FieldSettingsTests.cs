using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Championships.Contracts;
using IntegrationTests.Matches;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;
using static IntegrationTests.Owner.OwnerHarness;

namespace IntegrationTests.Owner;

/// <summary>O-09: new fields, what may change while people have booked, and fields that are switched off.</summary>
[Collection(PostgresCollection.Name)]
public sealed class FieldSettingsTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly OwnerHarness _harness = new(postgres);

    public Task InitializeAsync() => _harness.InitializeAsync();

    public async Task DisposeAsync()
    {
        var errors = _harness.Matches.Api.Errors.ToArray();
        await _harness.DisposeAsync();
        errors.ShouldBeEmpty("unexpected exceptions behind a 500");
    }

    private HttpClient Anyone => _harness.Matches.Api.CreateClient();

    // ---- rights and the form ----

    [Fact]
    public async Task Only_the_owner_should_open_add_and_change_fields()
    {
        var url = $"{Panel}/fields/{_harness.Field}";
        var form = await _harness.FieldFormAsync(_harness.Field, ("name", "Yeni"));
        foreach (var who in new[] { _harness.Manager, _harness.Scanner, _harness.Admin })
        {
            (await who.GetAsync(url)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await _harness.PutFieldAsync(_harness.Field, form, who)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await _harness.AddFieldAsync(who)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        await ShouldFailAsync(await _harness.Stranger.GetAsync(url), HttpStatusCode.NotFound, "Fields.FieldNotFound");
        await ShouldFailAsync(await _harness.PutFieldAsync(_harness.Field, form, _harness.Stranger), HttpStatusCode.NotFound, "Fields.FieldNotFound");
        await ShouldFailAsync(await _harness.AddFieldAsync(_harness.Stranger), HttpStatusCode.NotFound, "Fields.ComplexNotFound");
        await ShouldFailAsync(await _harness.PutFieldAsync(Guid.NewGuid(), form), HttpStatusCode.NotFound, "Fields.FieldNotFound");
    }

    [Fact]
    public async Task A_new_field_should_be_visible_only_after_its_prices()
    {
        var request = Guid.NewGuid();
        var created = await _harness.AddFieldAsync(_harness.Owner, request);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var field = await JsonOf(created);
        var id = field.GetProperty("id").GetGuid();
        (TextOf(field, "name"), TextOf(field, "version"), TextOf(field, "isActive"), TextOf(field, "hasPrices"), TextOf(field, "canChangeFormat"))
            .ShouldBe(("Meydança №3", "0", "True", "False", "True"));
        (TextOf(field, "minBookingMinutes"), TextOf(field, "slotStepMinutes")).ShouldBe(("60", "30"));

        // The same request again, and with another body.
        var repeated = await _harness.AddFieldAsync(_harness.Owner, request);
        (repeated.StatusCode, (await JsonOf(repeated)).GetProperty("id").GetGuid()).ShouldBe((HttpStatusCode.OK, id));
        await ShouldFailAsync(
            await _harness.AddFieldAsync(_harness.Owner, request, name: "Başqa"), HttpStatusCode.Conflict, "Fields.RequestPayloadMismatch");

        (await Anyone.GetAsync($"/api/v1/fields/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var player = await _harness.Matches.PlayerAsync();
        (await CodeOf(await _harness.Matches.PostHoldAsync(player, id, _harness.Tomorrow))).ShouldBe("Bookings.OutsideOpeningHours");
        (await CodeOf(await _harness.PostOwnAsync(_harness.Owner, _harness.Tomorrow, field: id))).ShouldBe("Created");   // has its own price
        var card = (await JsonOf(await _harness.Owner.GetAsync($"{Panel}/complexes"))).GetProperty("items")[0].GetProperty("fields");
        card.EnumerateArray().Select(f => $"{TextOf(f, "name")} {TextOf(f, "hasPrices")}")
            .ShouldBe(["Meydança №1 True", "Meydança №2 True", "Meydança №3 False"]);

        await _harness.SavePricesAsync(_ => 7000, id);

        var seen = (await JsonOf(await Anyone.GetAsync($"/api/v1/fields/{id}"))).GetProperty("field");
        (TextOf(seen, "priceFromMinor"), TextOf(seen, "format")).ShouldBe(("7000", "5x5"));
        (await _harness.Matches.PostHoldAsync(player, id, _harness.Tomorrow.AddHours(2))).StatusCode.ShouldBe(HttpStatusCode.Created);
        TextOf(await JsonOf(await _harness.Owner.GetAsync($"{Panel}/fields/{id}")), "priceToMinor").ShouldBe("7000");
    }

    [Fact]
    public async Task Repeated_requests_at_once_should_add_one_field_and_twenty_should_be_the_limit()
    {
        var request = Guid.NewGuid();
        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => _harness.AddFieldAsync(_harness.Owner, request)));
        answers.Count(a => a.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        answers.Count(a => a.StatusCode == HttpStatusCode.OK).ShouldBe(4);

        for (var i = 4; i < 19; i++)
        {
            (await _harness.AddFieldAsync(_harness.Owner, name: $"№{i}")).StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        var codes = await Task.WhenAll((await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => _harness.AddFieldAsync(_harness.Owner)))).Select(CodeOf));
        codes.Count(c => c == "Created").ShouldBe(2);
        codes.Count(c => c == "Fields.TooManyFields").ShouldBe(3);
        (await _harness.CountAsync($"fields.fields WHERE complex_id = '{_harness.Complex.Id}'")).ShouldBe(20);
    }

    [Fact]
    public async Task A_wrong_field_should_not_be_saved()
    {
        (string Part, object? Value, string Code)[] wrong =
        [
            ("name", " ", "Validation.Name"), ("name", new string('a', 61), "Validation.Name"), ("name", "a\0", "Validation.Name"), ("name", null, "Validation.Name"),
            ("format", "9x9", "Validation.Format"), ("format", null, "Validation.Format"), ("surface", "Ice", "Validation.Surface"),
            ("lengthMeters", 5, "Validation.LengthMeters"), ("widthMeters", 151, "Validation.WidthMeters"), ("isActive", null, "Validation.IsActive"),
        ];
        foreach (var (part, value, code) in wrong)
        {
            var response = await _harness.PutFieldAsync(_harness.Field, (part, value));
            (response.StatusCode, await CodeOf(response)).ShouldBe((HttpStatusCode.BadRequest, code), part);
        }

        (await CodeOf(await _harness.AddFieldAsync(_harness.Owner, format: "9x9"))).ShouldBe("Validation.Format");
        (await CodeOf(await _harness.AddFieldAsync(_harness.Owner, Guid.Empty))).ShouldBe("Validation.RequestId");
    }

    // ---- changing ----

    [Fact]
    public async Task Name_and_size_should_change_any_time_but_the_format_not_under_players()
    {
        var match = await _harness.Matches.MatchAsync(start: _harness.Tomorrow, field: _harness.Field);
        (await _harness.FieldFormAsync(_harness.Field))["canChangeFormat"]!.GetValue<bool>().ShouldBeFalse();
        var old = await _harness.FieldFormAsync(_harness.Field, ("name", "Köhnə forma"));

        var saved = await JsonOf(await _harness.PutFieldAsync(_harness.Field, ("name", " Böyük meydança "), ("surface", "Parquet"), ("lengthMeters", null)));
        (TextOf(saved, "name"), TextOf(saved, "surface"), TextOf(saved, "version")).ShouldBe(("Böyük meydança", "Parquet", "1"));
        saved.GetProperty("lengthMeters").ValueKind.ShouldBe(JsonValueKind.Null);
        await ShouldFailAsync(await _harness.PutFieldAsync(_harness.Field, old), HttpStatusCode.Conflict, "Fields.FieldChanged");
        await _harness.UntilAsync(async () => (await ViewAsync(match.Captain, match)).GetRawText().Contains("Böyük meydança"), "the match has the old name");

        await ShouldFailAsync(await _harness.PutFieldAsync(_harness.Field, ("format", "6x6")), HttpStatusCode.Conflict, "Fields.FieldHasBookings");
        await ShouldFailAsync(await _harness.PutFieldAsync(_harness.Field, ("indoor", false)), HttpStatusCode.Conflict, "Fields.FieldHasBookings");

        // An own booking does not care; a hold and a game do.
        await _harness.OwnAsync(_harness.Tomorrow, field: _harness.SecondField);
        await JsonOf(await _harness.PutFieldAsync(_harness.SecondField, ("format", "8x8")));
        await GameAsync(_harness.SecondField, _harness.Tomorrow.AddHours(3));
        await ShouldFailAsync(await _harness.PutFieldAsync(_harness.SecondField, ("format", "7x7")), HttpStatusCode.Conflict, "Fields.FieldHasBookings");

        // After the match it is free to change.
        _harness.Matches.Clock.Advance(TimeSpan.FromDays(2));
        await JsonOf(await _harness.PutFieldAsync(_harness.Field, ("format", "6x6"), ("indoor", false)));
        (await _harness.Matches.ScalarAsync<string>($"SELECT format FROM matches.matches WHERE id = '{match.Id}'")).ShouldBe("5x5");

        // A repeat of the last request changes nothing and writes nothing.
        var repeat = await _harness.FieldFormAsync(_harness.Field, ("version", 0));
        TextOf(await JsonOf(await _harness.PutFieldAsync(_harness.Field, repeat)), "version").ShouldBe("2");
        (await _harness.OwnerLogAsync()).ShouldBe("FieldChanged, FieldChanged, FieldChanged");
    }

    // ---- switched off ----

    [Fact]
    public async Task A_field_that_is_switched_off_should_take_nothing_new_and_keep_what_it_has()
    {
        var match = await _harness.Matches.MatchAsync(start: _harness.Tomorrow, field: _harness.Field);
        var own = (await _harness.OwnAsync(_harness.Tomorrow.AddHours(2))).Single();
        var holder = await _harness.Matches.PlayerAsync();
        var hold = await _harness.Matches.HoldAsync(holder, _harness.Tomorrow.AddHours(4), _harness.Field);
        (await SearchAsync()).ShouldContain(_harness.Field);

        await JsonOf(await _harness.PutFieldAsync(_harness.Field, ("isActive", false)));

        (await SearchAsync()).ShouldNotContain(_harness.Field);
        (await Anyone.GetAsync($"/api/v1/fields/{_harness.Field}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var player = await _harness.Matches.PlayerAsync();
        (await CodeOf(await _harness.Matches.PostHoldAsync(player, _harness.Field, _harness.Tomorrow.AddHours(6)))).ShouldBe("Bookings.FieldNotFound");
        (await CodeOf(await _harness.PostOwnAsync(_harness.Owner, _harness.Tomorrow.AddHours(6)))).ShouldBe("Bookings.SlotTaken");
        (await GameAsync(_harness.Field, _harness.Tomorrow.AddHours(6))).ShouldBe(0);
        foreach (var date in (await JsonOf(await _harness.CheckOwnAsync(_harness.Owner, _harness.Tomorrow.AddHours(6), weeks: 3))).GetProperty("dates").EnumerateArray())
        {
            TextOf(date, "problem").ShouldBe("Closed");
        }

        // What exists goes on, also a match that is being filled in.
        (await _harness.StatusAsync(match.BookingId)).ShouldBe("Confirmed");
        (await _harness.StatusAsync(own)).ShouldBe("Confirmed");
        (await PostMatchAsync(holder, hold)).IsSuccessStatusCode.ShouldBeTrue();
        (await JoinAsync(player, match)).IsSuccessStatusCode.ShouldBeTrue();

        // The calendar shows it to the manager too.
        var calendar = await JsonOf(await _harness.GetCalendarAsync(_harness.Manager, $"?date={DateOf(_harness.Tomorrow)}"));
        calendar.GetProperty("fields").EnumerateArray().Select(f => TextOf(f, "isActive")).ShouldBe(["False", "True"]);
        var place = (await JsonOf(await _harness.Manager.GetAsync($"{Panel}/workplaces"))).GetProperty("items")[0];
        place.GetProperty("fields").EnumerateArray().Select(f => TextOf(f, "isActive")).ShouldBe(["False", "True"]);

        await JsonOf(await _harness.PutFieldAsync(_harness.Field, ("isActive", true)));
        (await SearchAsync()).ShouldContain(_harness.Field);
        (await CodeOf(await _harness.PostOwnAsync(_harness.Owner, _harness.Tomorrow.AddHours(6)))).ShouldBe("Created");
        (await _harness.OwnerLogAsync()).ShouldBe("FieldSwitchedOff, FieldSwitchedOn");

        async Task<List<Guid>> SearchAsync()
        {
            var (found, total) = (new List<Guid>(), 0);
            for (var page = 1; page == 1 || found.Count < total; page++)
            {
                var answer = await JsonOf(await Anyone.GetAsync($"/api/v1/fields?pageSize=50&page={page}"));
                var items = answer.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();
                items.ShouldNotBeEmpty();
                found.AddRange(items);
                total = answer.GetProperty("total").GetInt32();
            }
            return found;
        }
    }

    // ---- races ----

    [Fact]
    public async Task Nobody_should_take_an_hour_of_a_field_that_is_being_switched_off()
    {
        var player = await _harness.Matches.PlayerAsync();
        var (off, on) = (await _harness.FieldFormAsync(_harness.Field, ("isActive", false)), true);

        var (switched, hold) = await _harness.QueuedAsync(
            _harness.Field, () => _harness.PutFieldAsync(_harness.Field, off), () => _harness.Matches.PostHoldAsync(player, _harness.Field, _harness.Tomorrow));
        (await CodeOf(switched), await CodeOf(hold)).ShouldBe(("OK", "Bookings.FieldNotFound"));

        off = await AgainAsync();
        (switched, var own) = await _harness.QueuedAsync(
            _harness.Field, () => _harness.PutFieldAsync(_harness.Field, off), () => _harness.PostOwnAsync(_harness.Owner, _harness.Tomorrow));
        (await CodeOf(switched), await CodeOf(own)).ShouldBe(("OK", "Bookings.SlotTaken"));

        off = await AgainAsync();
        (switched, var games) = await _harness.QueuedAsync(
            _harness.Field, () => _harness.PutFieldAsync(_harness.Field, off), () => GameAsync(_harness.Field, _harness.Tomorrow));
        (await CodeOf(switched), games).ShouldBe(("OK", 0));

        // First come, first served: the hold stays on a field that is then switched off.
        off = await AgainAsync();
        var (first, second) = await _harness.QueuedAsync(
            _harness.Field, () => _harness.Matches.PostHoldAsync(player, _harness.Field, _harness.Tomorrow), () => _harness.PutFieldAsync(_harness.Field, off));
        (await CodeOf(first), await CodeOf(second)).ShouldBe(("Created", "OK"));

        async Task<System.Text.Json.Nodes.JsonObject> AgainAsync()
        {
            await JsonOf(await _harness.PutFieldAsync(_harness.Field, ("isActive", on)));
            return await _harness.FieldFormAsync(_harness.Field, ("isActive", false));
        }
    }

    [Fact]
    public async Task The_format_should_not_change_under_a_hold()
    {
        var player = await _harness.Matches.PlayerAsync();
        var form = await _harness.FieldFormAsync(_harness.Field, ("format", "6x6"));

        var (hold, format) = await _harness.QueuedAsync(
            _harness.Field, () => _harness.Matches.PostHoldAsync(player, _harness.Field, _harness.Tomorrow), () => _harness.PutFieldAsync(_harness.Field, form));
        (await CodeOf(hold), await CodeOf(format)).ShouldBe(("Created", "Fields.FieldHasBookings"));

        // A hold of the new format gives a match of the new format.
        var (bigger, later) = await _harness.QueuedAsync(
            _harness.SecondField,
            async () => await _harness.PutFieldAsync(_harness.SecondField, ("format", "8x8")),
            async () => await _harness.Matches.PostHoldAsync(await _harness.Matches.PlayerAsync(), _harness.SecondField, _harness.Tomorrow));
        (await CodeOf(bigger), await CodeOf(later)).ShouldBe(("OK", "Created"));

        for (var round = 0; round < 6; round++)
        {
            await using var harness = new OwnerHarness(postgres);
            await harness.InitializeAsync();
            var (captain, sixes) = (await harness.Matches.PlayerAsync(), await harness.FieldFormAsync(harness.Field, ("format", "6x6")));
            var changing = harness.PutFieldAsync(harness.Field, sixes);
            var holding = harness.Matches.PostHoldAsync(captain, harness.Field, harness.Tomorrow);
            var (changed, held) = (await changing, await JsonOf(await holding));
            var match = (await JsonOf(await PostMatchAsync(captain, held.GetProperty("bookingId").GetGuid()))).GetProperty("id").GetGuid();
            (await harness.Matches.ScalarAsync<string>($"SELECT format FROM matches.matches WHERE id = '{match}'"))
                .ShouldBe(changed.IsSuccessStatusCode ? "6x6" : "5x5");
        }
    }

    [Fact]
    public async Task Two_forms_of_one_field_should_not_overwrite_each_other()
    {
        var forms = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => _harness.FieldFormAsync(_harness.Field, ("name", $"Ad {i}"))));
        var codes = await Task.WhenAll((await Task.WhenAll(forms.Select(f => _harness.PutFieldAsync(_harness.Field, f)))).Select(CodeOf));
        codes.Order().ShouldBe(["Fields.FieldChanged", "Fields.FieldChanged", "Fields.FieldChanged", "OK"]);
    }

    /// <summary>A championship asks for an hour. How many games the field has after that.</summary>
    private async Task<long> GameAsync(Guid field, DateTimeOffset at)
    {
        await _harness.Matches.SendAsync(new GameSlotRequestedV1(Guid.NewGuid(), _harness.Now, 1, Guid.NewGuid(), field, at, at.AddHours(1)));
        return await _harness.CountAsync($"bookings.bookings WHERE field_id = '{field}' AND kind = 'Championship' AND status = 'Confirmed'");
    }
}
