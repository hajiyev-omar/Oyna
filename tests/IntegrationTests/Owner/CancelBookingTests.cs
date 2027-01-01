using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IntegrationTests.Matches;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;
using static IntegrationTests.Owner.OwnerHarness;

namespace IntegrationTests.Owner;

/// <summary>O-05b and the same by an admin (T10): one outcome, the reason for the players, no price for anybody.</summary>
[Collection(PostgresCollection.Name)]
public sealed class CancelBookingTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Reason = "Meydançada su borusu partlayıb";

    private readonly OwnerHarness _harness = new(postgres);

    public Task InitializeAsync() => _harness.InitializeAsync();

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    [Fact]
    public async Task The_owner_should_cancel_a_match_and_the_players_should_read_why()
    {
        var match = await _harness.Matches.MatchAsync(start: _harness.Tomorrow, field: _harness.Field);
        var players = await _harness.Matches.FillAsync(match);

        (await CancelAsync(_harness.Owner, match.BookingId, $"  {Reason} ")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var view = await _harness.CancelledMatchAsync(match);
        (TextOf(view, "cancelReason"), TextOf(view, "cancelNote"), view.GetProperty("closingReason").ValueKind)
            .ShouldBe(("ByOwner", Reason, JsonValueKind.Null));
        TextOf(await ViewAsync(players[0], match), "cancelNote").ShouldBe(Reason);
        (await _harness.StatusAsync(match.BookingId)).ShouldBe("Cancelled ByOwner");
        (await _harness.LogAsync(match.BookingId)).ShouldBe("BookingCancelled Owner Match");

        var booking = await BookingAsync(_harness.Manager, match.BookingId);
        (TextOf(booking, "status"), TextOf(booking, "canCancel")).ShouldBe(("Cancelled", "False"));
        (TextOf(booking.GetProperty("cancelled"), "cancelledBy"), TextOf(booking.GetProperty("cancelled"), "note")).ShouldBe(("ByOwner", Reason));
        booking.GetProperty("match").GetProperty("players").GetArrayLength().ShouldBe(10);
        (await _harness.StatesAsync(_harness.Tomorrow)).ShouldBe(string.Empty);

        // The slot is free at once.
        await _harness.Matches.HoldAsync(await _harness.Matches.PlayerAsync(), _harness.Tomorrow, _harness.Field);
    }

    /// <summary>Full, late and with a player who left late: the worst case for the rating.</summary>
    [Fact]
    public async Task Nobody_should_lose_rating_or_get_a_no_show()
    {
        var match = await _harness.Matches.MatchAsync(start: _harness.Now.AddHours(4), field: _harness.Field);
        var players = await _harness.Matches.FillAsync(match);
        (await LeaveAsync(players[0], match)).EnsureSuccessStatusCode();

        (await CancelAsync(_harness.Owner, match.BookingId)).EnsureSuccessStatusCode();
        await _harness.CancelledMatchAsync(match);
        await _harness.Matches.GatheringEndedAsync(match);
        _harness.Matches.Clock.Advance(TimeSpan.FromDays(3));
        await _harness.Matches.BookingEndedAsync(match);

        (await _harness.StatusAsync(match.BookingId)).ShouldBe("Cancelled ByOwner");
        (await _harness.CountAsync($"players.rating_changes WHERE match_id = '{match.Id}'")).ShouldBe(0);
        (await _harness.CountAsync($"access.no_shows WHERE match_id = '{match.Id}'")).ShouldBe(0);
    }

    [Fact]
    public async Task An_admin_should_cancel_any_booking_of_players_and_owners()
    {
        var match = await _harness.Matches.MatchAsync(start: _harness.Tomorrow, field: _harness.Field);
        var own = (await _harness.OwnAsync(_harness.Tomorrow.AddHours(2)))[0];

        (await _harness.CancelAsAdminAsync(match.BookingId, Reason)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _harness.CancelAsAdminAsync(own, Reason)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var view = await _harness.CancelledMatchAsync(match);
        (TextOf(view, "cancelReason"), TextOf(view, "cancelNote")).ShouldBe(("ByAdmin", Reason));
        (await _harness.LogAsync(match.BookingId)).ShouldBe("BookingCancelled Admin Match");
        (await _harness.LogAsync(own)).ShouldBe("OwnBookingCreated Owner, BookingCancelled Admin Own");
        (await _harness.Matches.ScalarAsync<string>($"SELECT reason FROM bookings.actions WHERE booking_id = '{match.BookingId}'")).ShouldBe(Reason);

        await ShouldFailAsync(await _harness.CancelAsAdminAsync(Guid.NewGuid()), HttpStatusCode.NotFound, "Bookings.BookingNotFound");
        foreach (var who in new[] { _harness.Owner, _harness.Manager, match.Captain.Http })
        {
            (await who.PostAsJsonAsync($"/api/v1/admin/bookings/{own}/cancel", new { reason = Reason })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task A_second_person_should_hear_who_was_first_and_the_first_may_repeat()
    {
        var match = await _harness.Matches.MatchAsync(start: _harness.Tomorrow, field: _harness.Field);
        (await CancelAsync(_harness.Owner, match.BookingId)).EnsureSuccessStatusCode();

        (await CancelAsync(_harness.Owner, match.BookingId, "Another reason")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var refused = await _harness.CancelAsAdminAsync(match.BookingId);
        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var problem = await refused.Content.ReadFromJsonAsync<JsonElement>();
        (TextOf(problem, "code"), TextOf(problem, "cancelledBy")).ShouldBe(("Bookings.AlreadyCancelled", "ByOwner"));
        (await _harness.LogAsync(match.BookingId)).ShouldBe("BookingCancelled Owner Match");
        TextOf((await BookingAsync(_harness.Owner, match.BookingId)).GetProperty("cancelled"), "note").ShouldBe("Su borusu partlayıb");
    }

    [Fact]
    public async Task Only_what_has_not_started_should_be_cancelled()
    {
        var match = await _harness.Matches.MatchAsync(start: _harness.Tomorrow, field: _harness.Field);
        var hold = await _harness.Matches.HoldAsync(await _harness.Matches.PlayerAsync(), _harness.Tomorrow.AddHours(1), _harness.Field);
        var released = await _harness.Matches.HoldAsync(await _harness.Matches.PlayerAsync(), _harness.Tomorrow.AddHours(2), _harness.Field);

        foreach (var reason in new[] { "", "  a ", new string('a', 501), "abc\0" })
        {
            (await CancelAsync(_harness.Owner, match.BookingId, reason)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await _harness.CancelAsAdminAsync(match.BookingId, reason)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        (await CancelAsync(_harness.Owner, hold)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _harness.LogAsync(hold)).ShouldBe("BookingCancelled Owner Hold");
        _harness.Matches.Clock.Advance(TimeSpan.FromMinutes(10));
        var overdue = await CancelAsync(_harness.Owner, released);
        await ShouldFailAsync(overdue, HttpStatusCode.Conflict, "Bookings.AlreadyCancelled");

        _harness.Matches.Clock.SetUtcNow(match.Start);
        await ShouldFailAsync(await CancelAsync(_harness.Owner, match.BookingId), HttpStatusCode.Conflict, "Bookings.AlreadyStarted");
        await ShouldFailAsync(await _harness.CancelAsAdminAsync(match.BookingId), HttpStatusCode.Conflict, "Bookings.AlreadyStarted");
        (await _harness.StatusAsync(match.BookingId)).ShouldBe("Confirmed");
    }

    // ---- races ----

    /// <summary>The owner, an admin and the captain at once: one reason in both modules, and the others hear it.</summary>
    [Fact]
    public async Task Of_three_who_cancel_at_once_one_should_decide()
    {
        for (var round = 0; round < 6; round++)
        {
            var match = await _harness.Matches.MatchAsync(start: _harness.Tomorrow.AddHours(round), field: _harness.Field);

            var answers = await Task.WhenAll(
                CancelAsync(_harness.Owner, match.BookingId),
                _harness.CancelAsAdminAsync(match.BookingId),
                MatchHarness.CancelAsync(match.Captain, match));

            answers.Count(a => a.StatusCode == HttpStatusCode.NoContent).ShouldBe(1);
            var winner = new[] { "ByOwner", "ByAdmin", "ByCaptain" }[Array.FindIndex(answers, a => a.IsSuccessStatusCode)];
            foreach (var code in await Task.WhenAll(answers.Where(a => !a.IsSuccessStatusCode).Select(CodeOf)))
            {
                code.ShouldBeOneOf("Bookings.AlreadyCancelled", "Matches.NotActive");
            }

            TextOf(await _harness.CancelledMatchAsync(match), "cancelReason").ShouldBe(winner);
            await _harness.Matches.WaitForBookingAsync(match.BookingId, "Cancelled");
            (await _harness.StatusAsync(match.BookingId)).ShouldBe($"Cancelled {winner}");
            (await _harness.LogAsync(match.BookingId)).ShouldBe(winner == "ByCaptain" ? "" : $"BookingCancelled {winner[2..]} Match");
        }

        _harness.Matches.Api.Errors.ShouldBeEmpty();
    }

    /// <summary>A match that was full late and is not now: the timer would take rating from who left, the owner would not.</summary>
    [Fact]
    public async Task The_owner_and_the_gathering_timer_at_once_should_give_one_reason_and_its_consequences()
    {
        for (var round = 0; round < 4; round++)
        {
            var match = await _harness.Matches.MatchAsync(start: _harness.Now.AddHours(4), field: round % 2 == 0 ? _harness.Field : _harness.SecondField);
            var left = (await _harness.Matches.FillAsync(match, upTo: round % 2 == 0 ? 10 : 14))[0];
            (await LeaveAsync(left, match)).EnsureSuccessStatusCode();
            _harness.Matches.Clock.Advance(TimeSpan.FromHours(3));

            var (cancel, timer) = (CancelAsync(_harness.Owner, match.BookingId), _harness.Matches.GatheringEndedAsync(match));
            await timer;
            var owner = (await cancel).IsSuccessStatusCode;

            TextOf(await _harness.CancelledMatchAsync(match), "cancelReason").ShouldBe(owner ? "ByOwner" : "NotGathered");
            await _harness.Matches.WaitForBookingAsync(match.BookingId, "Cancelled");
            (await _harness.StatusAsync(match.BookingId)).ShouldBe(owner ? "Cancelled ByOwner" : "Cancelled NotGathered");
            await Task.Delay(300);
            (await _harness.CountAsync($"players.rating_changes WHERE match_id = '{match.Id}'")).ShouldBe(owner ? 0 : 1);
            _harness.Matches.Clock.Advance(TimeSpan.FromHours(20));
        }
    }

    [Fact]
    public async Task Cancelling_a_hold_while_its_match_is_made_should_leave_both_or_none()
    {
        for (var round = 0; round < 6; round++)
        {
            var captain = await _harness.Matches.PlayerAsync();
            var hold = await _harness.Matches.HoldAsync(captain, _harness.Tomorrow.AddHours(round), _harness.Field);

            var answers = await Task.WhenAll(PostMatchAsync(captain, hold), CancelAsync(_harness.Owner, hold));

            answers[1].StatusCode.ShouldBe(HttpStatusCode.NoContent);
            (await _harness.StatusAsync(hold)).ShouldBe("Cancelled ByOwner");
            if (answers[0].IsSuccessStatusCode)
            {
                var id = (await JsonOf(answers[0])).GetProperty("id").GetGuid();
                TextOf(await _harness.CancelledMatchAsync(new TestMatch(id, hold, _harness.Field, captain, default)), "cancelReason").ShouldBe("ByOwner");
            }
            else
            {
                (await _harness.CountAsync($"matches.matches WHERE booking_id = '{hold}'")).ShouldBe(0);
            }
        }
    }
}
