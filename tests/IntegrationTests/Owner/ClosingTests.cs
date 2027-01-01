using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IntegrationTests.Matches;
using Npgsql;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;
using static IntegrationTests.Owner.OwnerHarness;

namespace IntegrationTests.Owner;

/// <summary>O-06: closing time with and without its bookings, and opening it again.</summary>
[Collection(PostgresCollection.Name)]
public sealed class ClosingTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly OwnerHarness _harness = new(postgres);

    public Task InitializeAsync() => _harness.InitializeAsync();

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    [Fact]
    public async Task The_check_should_name_what_is_in_the_period_and_cancel_should_take_exactly_that()
    {
        var noon = _harness.Tomorrow;
        var match = await _harness.Matches.MatchAsync(start: noon, field: _harness.Field);
        var own = (await _harness.OwnAsync(noon.AddHours(1)))[0];
        var hold = await _harness.Matches.HoldAsync(await _harness.Matches.PlayerAsync(), noon.AddHours(2), _harness.Field);
        var outside = (await _harness.OwnAsync(noon.AddHours(4)))[0];

        var affected = (await JsonOf(await _harness.CheckClosingAsync(_harness.Owner, noon.AddMinutes(30), noon.AddHours(4))))
            .GetProperty("affected").EnumerateArray().ToList();
        affected.Select(a => $"{TextOf(a, "bookingId")} {TextOf(a, "kind")} {TextOf(a, "canBeCancelled")}{TextOf(a, "stays")}")
            .ShouldBe([$"{match.BookingId} Match True", $"{own} Own True", $"{hold} Held True"]);
        (TextOf(affected[0], "captainName"), TextOf(affected[0], "players")).ShouldBe((match.Captain.Name, "1"));
        (TextOf(affected[1], "customerName"), TextOf(affected[1], "customerPhone")).ShouldBe(("Rauf Həsənov", "+994500001234"));

        // The hold came after the form was opened.
        var refused = await _harness.PostClosingAsync(_harness.Owner, noon.AddMinutes(30), noon.AddHours(4), "Cancel", [match.BookingId, own]);
        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var problem = await refused.Content.ReadFromJsonAsync<JsonElement>();
        (TextOf(problem, "code"), problem.GetProperty("affected").GetArrayLength()).ShouldBe(("Bookings.PeriodChanged", 3));
        (await _harness.StatusAsync(own)).ShouldBe("Confirmed");

        var closed = await JsonOf(await _harness.PostClosingAsync(
            _harness.Owner, noon.AddMinutes(30), noon.AddHours(4), "Cancel", [match.BookingId, own, hold, Guid.NewGuid()]));
        (TextOf(closed, "cancelled"), TextOf(closed, "stayed")).ShouldBe(("3", "0"));

        var view = await _harness.CancelledMatchAsync(match);
        (TextOf(view, "cancelReason"), TextOf(view, "closingReason"), view.GetProperty("cancelNote").ValueKind)
            .ShouldBe(("ByOwner", "Repair", JsonValueKind.Null));
        view.ToString().ShouldNotContain("Torun");   // the comment
        (await _harness.StatusAsync(hold)).ShouldBe("Cancelled ByOwner");
        (await _harness.StatusAsync(outside)).ShouldBe("Confirmed");
        (await _harness.StatesAsync(noon)).ShouldBe("12:30-16:00 Closed, 16:00-17:00 Own");
        (await _harness.LogAsync(match.BookingId)).ShouldBe("BookingCancelled Owner Match");
        (await _harness.CountAsync($"bookings.actions WHERE closing_id = '{TextOf(closed, "id")}'")).ShouldBe(4);
    }

    [Fact]
    public async Task Closing_only_free_hours_should_keep_bookings_and_close_their_hours_when_they_end()
    {
        var noon = _harness.Tomorrow;
        var match = await _harness.Matches.MatchAsync(start: noon.AddHours(1), field: _harness.Field);
        await _harness.ClosedAsync(noon, noon.AddHours(3));
        (await _harness.StatesAsync(noon)).ShouldBe("12:00-13:00 Closed, 13:00-14:00 Gathering, 14:00-15:00 Closed");

        var player = await _harness.Matches.PlayerAsync();
        await ShouldFailAsync(await _harness.Matches.PostHoldAsync(player, _harness.Field, noon), HttpStatusCode.Conflict, "Bookings.SlotTaken");
        (await HourAsync(noon)).ShouldBe("Taken");
        await JsonOf(await JoinAsync(player, match));   // the match goes on

        (await MatchHarness.CancelAsync(match.Captain, match)).EnsureSuccessStatusCode();
        await _harness.Matches.WaitForBookingAsync(match.BookingId, "Cancelled");
        (await _harness.StatesAsync(noon)).ShouldBe("12:00-15:00 Closed");
        await ShouldFailAsync(
            await _harness.Matches.PostHoldAsync(player, _harness.Field, noon.AddHours(1)), HttpStatusCode.Conflict, "Bookings.SlotTaken");

        async Task<string> HourAsync(DateTimeOffset at) =>
            TextOf((await JsonOf(await player.Http.GetAsync($"/api/v1/fields/{_harness.Field}/hours?date={DateOf(at)}")))
                .GetProperty("hours").EnumerateArray().Single(h => h.GetProperty("startsAt").GetDateTimeOffset() == at), "status");
    }

    [Fact]
    public async Task What_has_started_and_games_should_stay()
    {
        var own = (await _harness.OwnAsync(_harness.Now))[0];
        var (game, start) = (Guid.NewGuid(), _harness.Now.AddHours(2));
        await _harness.Matches.ExecuteAsync($"""
            INSERT INTO bookings.bookings (id, field_id, owner_id, kind, period, status, price_minor, version, created_at, updated_at)
            VALUES ('{game}', '{_harness.Field}', '{_harness.Complex.OwnerId}', 'Championship',
                tstzrange('{start:O}', '{start.AddHours(1):O}'), 'Confirmed', 6000, 1, now(), now())
            """);
        _harness.Matches.Clock.Advance(TimeSpan.FromMinutes(30));

        var affected = (await JsonOf(await _harness.CheckClosingAsync(_harness.Owner, _harness.Now, _harness.Now.AddHours(4)))).GetProperty("affected");
        affected.EnumerateArray().Select(a => $"{TextOf(a, "kind")} {TextOf(a, "canBeCancelled")} {TextOf(a, "stays")}")
            .ShouldBe(["Own False Started", "Game False Game"]);
        var closed = await JsonOf(await _harness.PostClosingAsync(_harness.Owner, _harness.Now, _harness.Now.AddHours(4), "Cancel"));

        (TextOf(closed, "cancelled"), TextOf(closed, "stayed")).ShouldBe(("0", "2"));
        (await _harness.StatusAsync(own), await _harness.StatusAsync(game)).ShouldBe(("Confirmed", "Confirmed"));
        await ShouldFailAsync(await CancelAsync(_harness.Owner, game), HttpStatusCode.Conflict, "Bookings.ChampionshipGame");
        await ShouldFailAsync(await CancelOwnAsync(_harness.Owner, game), HttpStatusCode.Conflict, "Bookings.ChampionshipGame");
        await ShouldFailAsync(await _harness.CancelAsAdminAsync(game), HttpStatusCode.Conflict, "Bookings.ChampionshipGame");
        TextOf(await BookingAsync(_harness.Owner, game), "kind").ShouldBe("Game");
        (await _harness.EntriesAsync(_harness.Now)).Select(e => TextOf(e, "state")).ShouldContain("Game");
    }

    [Fact]
    public async Task Opening_again_should_free_the_hours_but_bring_nothing_back()
    {
        var noon = _harness.Tomorrow;
        var own = (await _harness.OwnAsync(noon))[0];
        var closing = await _harness.ClosedAsync(noon, noon.AddHours(2), "Cancel", [own]);

        (await _harness.UndoAsync(_harness.Owner, closing)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _harness.UndoAsync(_harness.Owner, closing)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await _harness.StatesAsync(noon)).ShouldBe(string.Empty);
        (await _harness.StatusAsync(own)).ShouldBe("Cancelled ByOwner");
        (await _harness.CountAsync($"bookings.actions WHERE closing_id = '{closing}' AND action = 'ClosingUndone'")).ShouldBe(1);
        await _harness.OwnAsync(noon);

        var second = await _harness.ClosedAsync(noon.AddHours(1), noon.AddHours(2));
        _harness.Matches.Clock.SetUtcNow(noon.AddHours(1.5));
        (await _harness.UndoAsync(_harness.Owner, second)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var third = await _harness.ClosedAsync(noon.AddHours(1.5), noon.AddHours(2));
        _harness.Matches.Clock.SetUtcNow(noon.AddHours(2));
        await ShouldFailAsync(await _harness.UndoAsync(_harness.Owner, third), HttpStatusCode.Conflict, "Bookings.ClosingOver");
    }

    [Fact]
    public async Task A_wrong_period_should_be_refused_and_a_repeat_should_not_close_twice()
    {
        var noon = _harness.Tomorrow;
        (string Code, DateTimeOffset From, DateTimeOffset To)[] wrong =
        [
            ("InvalidPeriod", noon, noon),
            ("InvalidPeriod", noon.AddHours(1), noon),
            ("InvalidPeriod", noon.AddMinutes(10), noon.AddHours(1)),
            ("InThePast", _harness.Now.AddMinutes(-30), noon),
            ("TooFarAhead", noon, _harness.Now.AddDays(181)),
            ("OutsideOpeningHours", noon.AddHours(14), noon.AddHours(21)),   // 02:00 to 09:00
        ];
        foreach (var (code, from, to) in wrong)
        {
            await ShouldFailAsync(await _harness.PostClosingAsync(_harness.Owner, from, to), HttpStatusCode.BadRequest, $"Bookings.{code}");
        }

        (await _harness.PostClosingAsync(_harness.Owner, noon, noon.AddHours(1), "Ask")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await _harness.PostClosingAsync(_harness.Owner, noon, noon.AddHours(1), reason: "repair")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await _harness.PostClosingAsync(_harness.Owner, noon, noon.AddHours(1), comment: new string('a', 501))).StatusCode
            .ShouldBe(HttpStatusCode.BadRequest);

        var request = Guid.NewGuid();
        var answers = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => _harness.PostClosingAsync(_harness.Owner, noon, noon.AddDays(3), requestId: request)));
        answers.Select(a => a.StatusCode).Order().ShouldBe([.. Enumerable.Repeat(HttpStatusCode.OK, 4), HttpStatusCode.Created]);
        await ShouldFailAsync(
            await _harness.PostClosingAsync(_harness.Owner, noon, noon.AddDays(2), requestId: request),
            HttpStatusCode.Conflict, "Bookings.RequestPayloadMismatch");
        await ShouldFailAsync(
            await _harness.PostClosingAsync(_harness.Owner, noon.AddDays(3).AddHours(-1), noon.AddDays(4)), HttpStatusCode.Conflict, "Bookings.AlreadyClosed");
        (await _harness.StatesAsync(noon.AddDays(1))).ShouldBe("10:00-02:00 Closed", "a closing of days covers only the open hours");
    }

    // ---- races ----

    [Fact]
    public async Task Closing_and_booking_at_once_should_leave_no_booking_that_nobody_was_shown()
    {
        for (var round = 0; round < 5; round++)
        {
            var start = _harness.Tomorrow.AddHours(2 * round);
            var players = new[] { await _harness.Matches.PlayerAsync(), await _harness.Matches.PlayerAsync() };
            var close = _harness.PostClosingAsync(_harness.Owner, start, start.AddHours(2), "Cancel");
            var others = new[]
            {
                _harness.Matches.PostHoldAsync(players[0], _harness.Field, start),
                _harness.Matches.PostHoldAsync(players[1], _harness.Field, start.AddHours(1)),
                _harness.PostOwnAsync(_harness.Manager, start.AddMinutes(30)),
            };

            var closed = await CodeOf(await close);
            var codes = await Task.WhenAll((await Task.WhenAll(others)).Select(CodeOf));

            codes.Except(["Created", "Bookings.SlotTaken"]).ShouldBeEmpty();
            closed.ShouldBe(codes.Contains("Created") ? "Bookings.PeriodChanged" : "Created");
        }

        _harness.Matches.Api.Errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task Two_closings_of_one_hour_should_not_both_be_saved()
    {
        var noon = _harness.Tomorrow;
        var answers = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(i => _harness.PostClosingAsync(_harness.Owner, noon.AddMinutes(30 * i), noon.AddHours(4))));

        (await Task.WhenAll(answers.Select(CodeOf))).Order().ShouldBe([.. Enumerable.Repeat("Bookings.AlreadyClosed", 4), "Created"]);
    }

    [Fact]
    public async Task The_database_should_refuse_a_booking_in_closed_time_and_a_changed_log()
    {
        var noon = _harness.Tomorrow;
        await _harness.ClosedAsync(noon, noon.AddHours(2));

        var refused = await Should.ThrowAsync<PostgresException>(() => _harness.Matches.ExecuteAsync($"""
            INSERT INTO bookings.bookings (id, field_id, owner_id, kind, period, status, price_minor, version, created_at, updated_at)
            VALUES (gen_random_uuid(), '{_harness.Field}', gen_random_uuid(), 'Own',
                tstzrange('{noon.AddHours(1):O}', '{noon.AddHours(3):O}'), 'Confirmed', 1, 1, now(), now())
            """));
        (refused.SqlState, refused.ConstraintName).ShouldBe(("23P01", "tr_bookings_not_closed"));

        foreach (var sql in new[] { "UPDATE bookings.actions SET reason = 'x'", "DELETE FROM bookings.actions", "TRUNCATE bookings.actions" })
        {
            (await Should.ThrowAsync<PostgresException>(() => _harness.Matches.ExecuteAsync(sql))).SqlState.ShouldBe("23001");
        }
    }
}
