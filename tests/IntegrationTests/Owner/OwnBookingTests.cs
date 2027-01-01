using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bookings.Contracts;
using IntegrationTests.Bookings;
using IntegrationTests.Matches;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;
using static IntegrationTests.Owner.OwnerHarness;

namespace IntegrationTests.Owner;

/// <summary>O-04b (T14): dates, repeats, customers and races with players.</summary>
[Collection(PostgresCollection.Name)]
public sealed class OwnBookingTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly OwnerHarness _harness = new(postgres);

    public Task InitializeAsync() => _harness.InitializeAsync();

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    [Fact]
    public async Task The_check_should_name_every_date_that_is_not_free_and_nothing_else_should_be_left_out()
    {
        var start = _harness.Tomorrow.AddHours(6);
        DateTimeOffset Week(int n) => start.AddDays(7 * n);
        await _harness.Matches.ExecuteAsync(
            $"DELETE FROM fields.hour_prices WHERE field_id = '{_harness.Field}' AND from_minute = 600 AND day = 'Sunday'");
        await _harness.OwnAsync(Week(1).AddMinutes(30));
        await _harness.ClosedAsync(Week(2).AddHours(-2), Week(2).AddMinutes(30));

        var check = await JsonOf(await _harness.CheckOwnAsync(_harness.Manager, start, weeks: 4));
        check.GetProperty("dates").EnumerateArray().Select(d => $"{d.GetProperty("startsAt").GetDateTimeOffset() == Week(0)} {TextOf(d, "problem")}".Trim())
            .ShouldBe(["True", "False Taken", "False Closed", "False"]);

        // Without the two dates on the form, with one of them, and with one too many nothing is saved.
        foreach (var skip in new DateTimeOffset[][] { [], [Week(1)], [Week(1), Week(2), Week(3)] })
        {
            var refused = await _harness.PostOwnAsync(_harness.Owner, start, 4, skip);
            refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            var problem = await refused.Content.ReadFromJsonAsync<JsonElement>();
            TextOf(problem, "code").ShouldBe("Bookings.DatesChanged");
            problem.GetProperty("dates").EnumerateArray().Select(d => TextOf(d, "problem")).ShouldBe(["", "Taken", "Closed", ""]);
        }

        var saved = await JsonOf(await _harness.PostOwnAsync(_harness.Owner, start, 4, [Week(2), Week(1)]));
        saved.GetProperty("bookings").EnumerateArray().Select(b => b.GetProperty("startsAt").GetDateTimeOffset()).ShouldBe([Week(0), Week(3)]);
        var numbers = saved.GetProperty("bookings").EnumerateArray().Select(b => b.GetProperty("number").GetInt64()).ToList();
        numbers.Distinct().Count().ShouldBe(2);

        var first = await BookingAsync(_harness.Manager, saved.GetProperty("bookings")[0].GetProperty("id").GetGuid());
        (TextOf(first, "kind"), TextOf(first, "status"), TextOf(first, "priceMinor"), TextOf(first, "canCancel")).ShouldBe(("Own", "Confirmed", "5500", "True"));
        first.GetProperty("own").ToString().ShouldBe(
            $$"""{"seriesId":"{{TextOf(saved, "seriesId")}}","customerName":"Rauf Həsənov","customerPhone":"+994500001234","note":"Ofis komandası","later":1}""");
    }

    [Fact]
    public async Task The_first_date_should_be_free_and_open()
    {
        var start = _harness.Tomorrow;
        await _harness.OwnAsync(start);
        await ShouldFailAsync(await _harness.PostOwnAsync(_harness.Owner, start, 2, [start]), HttpStatusCode.Conflict, "Bookings.SlotTaken");
        await _harness.ClosedAsync(start.AddHours(2), start.AddHours(3));
        await ShouldFailAsync(await _harness.PostOwnAsync(_harness.Owner, start.AddHours(2)), HttpStatusCode.Conflict, "Bookings.SlotTaken");
        await ShouldFailAsync(
            await _harness.PostOwnAsync(_harness.Owner, start.AddHours(13.5)), HttpStatusCode.BadRequest, "Bookings.OutsideOpeningHours");
        await JsonOf(await _harness.PostOwnAsync(_harness.Owner, start.AddHours(13)));   // the last hour of the night
    }

    [Fact]
    public async Task The_form_should_be_checked()
    {
        var start = _harness.Tomorrow;
        (string Code, Func<Task<HttpResponseMessage>> Call)[] wrong =
        [
            ("Bookings.InvalidPeriod", () => _harness.PostOwnAsync(_harness.Owner, start.AddMinutes(15))),
            ("Bookings.InvalidPeriod", () => _harness.PostOwnAsync(_harness.Owner, start, minutes: 30)),
            ("Bookings.InvalidPeriod", () => _harness.PostOwnAsync(_harness.Owner, start, minutes: 75)),
            ("Bookings.InvalidPeriod", () => _harness.PostOwnAsync(_harness.Owner, start, minutes: 750)),
            ("Bookings.InThePast", () => _harness.PostOwnAsync(_harness.Owner, _harness.Now.AddMinutes(-30))),
            ("Bookings.InThePast", () => _harness.PostOwnAsync(_harness.Owner, DateTimeOffset.MinValue)),
            ("Bookings.TooFarAhead", () => _harness.PostOwnAsync(_harness.Owner, _harness.Now.AddDays(61))),
            ("Bookings.TooFarAhead", () => _harness.PostOwnAsync(_harness.Owner, new DateTimeOffset(9999, 12, 31, 23, 0, 0, TimeSpan.Zero))),
            ("Validation", () => _harness.PostOwnAsync(_harness.Owner, start, weeks: 0)),
            ("Validation", () => _harness.PostOwnAsync(_harness.Owner, start, weeks: 9)),
            ("Validation", () => _harness.PostOwnAsync(_harness.Owner, start, name: " A ")),
            ("Validation", () => _harness.PostOwnAsync(_harness.Owner, start, name: "Ra\0uf")),
            ("Validation", () => _harness.PostOwnAsync(_harness.Owner, start, name: new string('a', 61))),
            ("Validation", () => _harness.PostOwnAsync(_harness.Owner, start, phone: "0500001234")),
            ("Validation", () => _harness.PostOwnAsync(_harness.Owner, start, phone: "+994500001234\n1")),
            ("Validation", () => _harness.PostOwnAsync(_harness.Owner, start, price: -1)),
            ("Validation", () => _harness.PostOwnAsync(_harness.Owner, start, price: 10_000_001)),
            ("Validation", () => _harness.PostOwnAsync(_harness.Owner, start, note: new string('a', 501))),
            ("Validation", () => _harness.PostOwnAsync(_harness.Owner, start, requestId: Guid.Empty)),
        ];
        foreach (var (index, (code, call)) in wrong.Index())
        {
            var response = await call();
            var actual = await CodeOf(response);
            (response.StatusCode, actual.StartsWith(code, StringComparison.Ordinal))
                .ShouldBe((HttpStatusCode.BadRequest, true), $"{index}: {actual}");
        }

        (await _harness.CountAsync($"bookings.bookings WHERE field_id = '{_harness.Field}'")).ShouldBe(0);
        // At the desk: the half hour that is running, without a phone, a price or a note.
        _harness.Matches.Clock.Advance(TimeSpan.FromMinutes(20));
        await JsonOf(await _harness.PostOwnAsync(_harness.Owner, _harness.Now.AddMinutes(-20), phone: null, price: 0, note: " "));
    }

    [Fact]
    public async Task An_hour_without_a_price_should_be_open_for_the_owner_only()
    {
        await _harness.Matches.ExecuteAsync($"DELETE FROM fields.hour_prices WHERE field_id = '{_harness.Field}'");
        var start = _harness.Tomorrow;

        (await JsonOf(await _harness.CheckOwnAsync(_harness.Owner, start))).GetProperty("priceMinor").ValueKind.ShouldBe(JsonValueKind.Null);
        await _harness.OwnAsync(start);
        await ShouldFailAsync(
            await _harness.Matches.PostHoldAsync(await _harness.Matches.PlayerAsync(), _harness.Field, start.AddHours(2)),
            HttpStatusCode.BadRequest, "Bookings.OutsideOpeningHours");
    }

    [Fact]
    public async Task A_repeated_request_should_give_the_same_series_and_other_data_a_conflict()
    {
        var (start, request) = (_harness.Tomorrow, Guid.NewGuid());
        var first = await _harness.PostOwnAsync(_harness.Owner, start, 3, requestId: request);
        var again = await _harness.PostOwnAsync(_harness.Owner, start, 3, requestId: request);

        (first.StatusCode, again.StatusCode).ShouldBe((HttpStatusCode.Created, HttpStatusCode.OK));
        (await JsonOf(again)).ToString().ShouldBe((await JsonOf(first)).ToString());
        await ShouldFailAsync(
            await _harness.PostOwnAsync(_harness.Owner, start, 3, requestId: request, name: "Other"),
            HttpStatusCode.Conflict, "Bookings.RequestPayloadMismatch");

        var parallel = Guid.NewGuid();
        var answers = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(_ => _harness.PostOwnAsync(_harness.Owner, start.AddHours(2), 3, requestId: parallel)));
        answers.Count(a => a.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        answers.Count(a => a.StatusCode == HttpStatusCode.OK).ShouldBe(5);

        // One id for two fields at the same moment: one of them is saved.
        var both = Guid.NewGuid();
        var fields = await Task.WhenAll(new[] { _harness.Field, _harness.SecondField }
            .Select(f => _harness.PostOwnAsync(_harness.Owner, start.AddHours(4), requestId: both, field: f)));
        (await Task.WhenAll(fields.Select(CodeOf))).ShouldBe(["Created", "Bookings.RequestPayloadMismatch"], ignoreOrder: true);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public async Task Own_bookings_and_holds_at_once_should_never_share_an_hour(int weeks)
    {
        var start = _harness.Tomorrow.AddHours(2);
        var players = new List<TestPlayer>();
        for (var i = 0; i < 6; i++)
        {
            players.Add(await _harness.Matches.PlayerAsync());
        }

        var holds = players.Select((p, i) => _harness.Matches.PostHoldAsync(p, _harness.Field, start.AddDays(weeks == 1 ? 0 : 7).AddMinutes(30 * (i % 2))));
        var own = Enumerable.Range(0, 4).Select(_ => _harness.PostOwnAsync(_harness.Owner, start, weeks));
        var answers = await Task.WhenAll(holds.Concat(own));

        var codes = await Task.WhenAll(answers.Select(CodeOf));
        codes.Except(["Created", "Bookings.SlotTaken", "Bookings.DatesChanged"]).ShouldBeEmpty();
        (await _harness.CountAsync($"""
            bookings.bookings a JOIN bookings.bookings b ON a.field_id = b.field_id AND a.id < b.id AND a.period && b.period
            WHERE a.field_id = '{_harness.Field}' AND a.status IN ('Held', 'Confirmed') AND b.status IN ('Held', 'Confirmed')
            """)).ShouldBe(0);

        // A series is saved whole or not at all.
        var dates = await _harness.CountAsync($"bookings.bookings WHERE field_id = '{_harness.Field}' AND kind = 'Own'");
        dates.ShouldBe(codes[6..].Count(c => c == "Created") * weeks);
        codes.Count(c => c == "Created").ShouldBe(1);
        _harness.Matches.Api.Errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_overdue_hold_should_step_aside()
    {
        var hold = await _harness.Matches.HoldAsync(await _harness.Matches.PlayerAsync(), _harness.Tomorrow, _harness.Field);
        await ShouldFailAsync(await _harness.PostOwnAsync(_harness.Owner, _harness.Tomorrow), HttpStatusCode.Conflict, "Bookings.SlotTaken");
        _harness.Matches.Clock.Advance(TimeSpan.FromMinutes(10));

        await _harness.OwnAsync(_harness.Now.AddDays(1).AddMinutes(-10));

        (await _harness.StatusAsync(hold)).ShouldBe("Expired");
    }

    [Fact]
    public async Task Cancelling_should_take_one_date_or_all_later_ones()
    {
        var ids = await _harness.OwnAsync(_harness.Tomorrow, weeks: 4);

        (await CancelOwnAsync(_harness.Manager, ids[1])).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await CancelOwnAsync(_harness.Manager, ids[1])).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await StatusesAsync()).ShouldBe("Confirmed, Cancelled ByOwner, Confirmed, Confirmed");
        (await CancelOwnAsync(_harness.Manager, ids[2], "ThisAndLater")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await StatusesAsync()).ShouldBe("Confirmed, Cancelled ByOwner, Cancelled ByOwner, Cancelled ByOwner");
        (await _harness.LogAsync(ids[3])).ShouldBe("OwnBookingCreated Owner, BookingCancelled Manager Own");

        (await CancelOwnAsync(_harness.Owner, ids[0], "All")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await ShouldFailAsync(await CancelAsync(_harness.Owner, ids[0]), HttpStatusCode.Conflict, "Bookings.WrongKind");
        var match = await _harness.Matches.MatchAsync(start: _harness.Tomorrow.AddHours(2), field: _harness.Field);
        await ShouldFailAsync(await CancelOwnAsync(_harness.Owner, match.BookingId), HttpStatusCode.Conflict, "Bookings.WrongKind");
        _harness.Matches.Clock.SetUtcNow(_harness.Tomorrow);
        await ShouldFailAsync(await CancelOwnAsync(_harness.Owner, ids[0]), HttpStatusCode.Conflict, "Bookings.AlreadyStarted");

        async Task<string> StatusesAsync() => string.Join(", ", await Task.WhenAll(ids.Select(_harness.StatusAsync)));
    }

    /// <summary>"Visible only to the owner side": every table and every answer that others can read.</summary>
    [Fact]
    public async Task The_customer_should_be_nowhere_else()
    {
        const string Name = "Gizli Müştəri";
        const string Phone = "+994500009911";
        const string Note = "Gizli qeyd";
        var start = _harness.Tomorrow;
        var id = (await JsonOf(await _harness.PostOwnAsync(_harness.Owner, start, name: Name, phone: Phone, note: Note)))
            .GetProperty("bookings")[0].GetProperty("id").GetGuid();
        (await _harness.CancelAsAdminAsync(id, $"{Name} gəlmir")).EnsureSuccessStatusCode();

        // The reason is for the log of the owner side only: it can name the customer, and there are no players to read it.
        for (var i = 0; i < 400 && BookingEventsHandler.For(id).Count == 0; i++)
        {
            await Task.Delay(25);
        }

        BookingEventsHandler.For(id).ShouldHaveSingleItem().ShouldBeOfType<BookingCancelledV1>().Note.ShouldBeNull();

        var player = await _harness.Matches.PlayerAsync();
        foreach (var url in new[] { $"/api/v1/fields/{_harness.Field}/hours?date={DateOf(start)}", $"/api/v1/fields/{_harness.Field}", $"{MatchesUrl}/{id}" })
        {
            (await (await player.Http.GetAsync(url)).Content.ReadAsStringAsync()).ShouldNotContain("Gizli");
        }

        // Every table of every schema, except the one they are kept in and the log with the reason.
        var tables = await _harness.Matches.ScalarAsync<string>("""
            SELECT string_agg(format('%I.%I', table_schema, table_name), ',') FROM information_schema.tables
            WHERE table_type = 'BASE TABLE' AND table_schema NOT IN ('pg_catalog', 'information_schema') AND table_name <> 'own_bookings'
              AND NOT (table_schema = 'bookings' AND table_name = 'actions')
            """);
        foreach (var table in tables.Split(','))
        {
            (await _harness.CountAsync(
                $"{table} t WHERE to_jsonb(t)::text LIKE '%{Name}%' OR to_jsonb(t)::text LIKE '%{Phone}%' OR to_jsonb(t)::text LIKE '%{Note}%'"))
                .ShouldBe(0, table);
        }

        // Messages are stored as bytes.
        (await _harness.CountAsync($"wolverine.wolverine_incoming_envelopes WHERE position('{Phone}'::bytea IN body) > 0")).ShouldBe(0);
    }
}
