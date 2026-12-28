using System.Net;
using System.Text.Json;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Matches;

/// <summary>Giving a place up: leaving, removing, handing over, cancelling, and what is left at the gathering deadline.</summary>
[Collection(PostgresCollection.Name)]
public sealed class LeaveMatchTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly MatchHarness _harness = new(postgres);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    // ---- leaving ----

    [Fact]
    public async Task Leaving_should_be_free_until_the_last_moment_and_late_from_then_on()
    {
        var match = await _harness.MatchAsync();
        var (early, late) = (await JoinedAsync(match), await JoinedAsync(match));

        _harness.Clock.SetUtcNow(match.Start.AddHours(-24).AddSeconds(-1));
        (await IsLateAsync(early, match)).ShouldBeFalse();
        _harness.Clock.SetUtcNow(match.Start.AddHours(-24));
        (await IsLateAsync(late, match)).ShouldBeTrue();

        (await IsLateAsync(early, match)).ShouldBeFalse();   // repeats
        (await IsLateAsync(late, match)).ShouldBeTrue();
        (await IsLateAsync(await _harness.PlayerAsync(), match)).ShouldBeFalse();
        (await _harness.TakenAsync(match)).ShouldBe(1);
        TextOf((await ViewAsync(late, match)).GetProperty("me"), "membership").ShouldBe("None");
    }

    [Fact]
    public async Task A_late_leave_should_remember_whether_the_place_was_taken_again()
    {
        var match = await _harness.MatchAsync();
        var (replaced, notReplaced) = (await JoinedAsync(match), await JoinedAsync(match));
        _harness.Clock.SetUtcNow(match.Start.AddHours(-20));
        await JsonOf(await LeaveAsync(replaced, match));
        _harness.Clock.Advance(TimeSpan.FromMinutes(1));
        await JsonOf(await LeaveAsync(notReplaced, match));

        var next = await JoinedAsync(match);

        (await ReplacedByAsync(match, replaced)).ShouldBe(next.Id);
        (await ReplacedByAsync(match, notReplaced)).ShouldBe(Guid.Empty);
        await JoinAsync(replaced, match);   // may come back, and takes the other place
        (await ReplacedByAsync(match, notReplaced)).ShouldBe(replaced.Id);
    }

    [Fact]
    public async Task A_friend_who_was_written_in_should_never_be_late_and_then_need_an_invitation()
    {
        var match = await _harness.MatchAsync();
        var friend = await _harness.PlayerAsync();
        await _harness.MakeFriendsAsync(match.Captain, friend);
        await WriteInAsync(match, friend);
        _harness.Clock.SetUtcNow(match.Start.AddHours(-5));

        (await IsLateAsync(friend, match)).ShouldBeFalse();

        await ShouldFailAsync(await JoinAsync(friend, match), HttpStatusCode.Conflict, "Matches.InvitationNeeded");
        await ShouldFailAsync(await WriteInAsync(match, friend), HttpStatusCode.Conflict, "Matches.InvitationNeeded");
    }

    [Fact]
    public async Task The_captain_should_not_leave_and_nobody_after_the_start()
    {
        var match = await _harness.MatchAsync();
        var player = await JoinedAsync(match);

        await ShouldFailAsync(await LeaveAsync(match.Captain, match), HttpStatusCode.Conflict, "Matches.CaptainCannotLeave");
        _harness.Clock.SetUtcNow(match.Start);
        await ShouldFailAsync(await LeaveAsync(player, match), HttpStatusCode.Conflict, "Matches.Started");
        await ShouldFailAsync(await CancelAsync(match.Captain, match), HttpStatusCode.Conflict, "Matches.Started");
        await ShouldFailAsync(await RemoveAsync(match.Captain, match, player), HttpStatusCode.Conflict, "Matches.Started");
        await ShouldFailAsync(await HandOverAsync(match.Captain, match, player), HttpStatusCode.Conflict, "Matches.Started");
    }

    [Fact]
    public async Task A_place_that_was_left_should_not_count_in_the_limit()
    {
        var player = await _harness.PlayerAsync();
        var one = await _harness.MatchAsync();
        var two = await _harness.MatchAsync(start: one.Start.AddDays(1));
        var three = await _harness.MatchAsync(start: one.Start.AddDays(2));
        await JsonOf(await JoinAsync(player, one));
        await JsonOf(await JoinAsync(player, two));
        (await CodeOf(await JoinAsync(player, three))).ShouldBe("Matches.TooManyActiveMatches");

        await JsonOf(await LeaveAsync(player, one));

        (await CodeOf(await JoinAsync(player, three))).ShouldBe("OK");
    }

    // ---- the captain ----

    [Fact]
    public async Task A_removed_player_should_come_back_only_by_a_personal_invitation()
    {
        var match = await _harness.MatchAsync();
        var player = await JoinedAsync(match);
        var other = await JoinedAsync(match);
        await _harness.MakeFriendsAsync(match.Captain, player);
        var code = TextOf(await JsonOf(await match.Captain.Http.GetAsync($"{MatchesUrl}/{match.Id}/invite-link")), "code");

        await ShouldFailAsync(await RemoveAsync(other, match, player), HttpStatusCode.Forbidden, "Matches.NotAllowed");
        await ShouldFailAsync(await RemoveAsync(match.Captain, match, match.Captain), HttpStatusCode.Conflict, "Matches.IsCaptain");
        (await RemoveAsync(match.Captain, match, player)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await RemoveAsync(match.Captain, match, player)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await ShouldFailAsync(await JoinAsync(player, match), HttpStatusCode.Conflict, "Matches.InvitationNeeded");
        await ShouldFailAsync(await JoinByCodeAsync(player, code), HttpStatusCode.Conflict, "Matches.InvitationNeeded");
        await JsonOf(await InviteAsync(match, player));
        (await CodeOf(await JoinAsync(player, match))).ShouldBe("OK");
    }

    [Fact]
    public async Task The_captain_should_hand_the_match_over_and_leave_in_one_step()
    {
        var match = await _harness.MatchAsync();
        var (next, third) = (await JoinedAsync(match), await JoinedAsync(match));
        var stranger = await _harness.PlayerAsync();

        await ShouldFailAsync(await HandOverAsync(match.Captain, match, stranger, leave: true), HttpStatusCode.NotFound, "Matches.PlayerNotInMatch");
        await ShouldFailAsync(await HandOverAsync(next, match, third), HttpStatusCode.Forbidden, "Matches.NotAllowed");
        await ShouldFailAsync(await HandOverAsync(stranger, match, match.Captain), HttpStatusCode.Forbidden, "Matches.NotAllowed");
        await ShouldFailAsync(
            await HandOverAsync(match.Captain, match, match.Captain, leave: true), HttpStatusCode.Conflict, "Matches.CaptainCannotLeave");

        (await HandOverAsync(match.Captain, match, next, leave: true)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await HandOverAsync(match.Captain, match, next, leave: true)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var view = await ViewAsync(next, match);
        (TextOf(view, "takenSeats"), TextOf(view.GetProperty("me"), "isCaptain")).ShouldBe(("2", "True"));
        await ShouldFailAsync(await CancelAsync(match.Captain, match), HttpStatusCode.Forbidden, "Matches.NotAllowed");
        (await CancelAsync(next, match)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Cancelling_should_free_the_slot_and_everyone_in_the_match()
    {
        var match = await _harness.MatchAsync();
        var player = await JoinedAsync(match);
        await ShouldFailAsync(await CancelAsync(player, match), HttpStatusCode.Forbidden, "Matches.NotAllowed");

        (await CancelAsync(match.Captain, match)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await CancelAsync(match.Captain, match)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var view = await ViewAsync(player, match);
        (TextOf(view, "status"), TextOf(view, "cancelReason"), TextOf(view, "takenSeats")).ShouldBe(("Cancelled", "ByCaptain", "2"));
        await _harness.WaitForBookingAsync(match.BookingId, "Cancelled");
        (await _harness.PostHoldAsync(await _harness.PlayerAsync(), match.FieldId, match.Start)).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await _harness.PostHoldAsync(player, Guid.NewGuid(), match.Start)).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task A_match_that_was_full_after_the_free_time_should_not_be_cancelled_by_the_captain()
    {
        var match = await _harness.MatchAsync();
        var players = await _harness.FillAsync(match);
        _harness.Clock.SetUtcNow(match.Start.AddHours(-24));

        await ShouldFailAsync(await CancelAsync(match.Captain, match), HttpStatusCode.Conflict, "Matches.TooLateToCancel");
        await JsonOf(await LeaveAsync(players[0], match));
        await ShouldFailAsync(await CancelAsync(match.Captain, match), HttpStatusCode.Conflict, "Matches.TooLateToCancel");
        TextOf((await ViewAsync(match.Captain, match)).GetProperty("me"), "canCancel").ShouldBe("False");
    }

    [Fact]
    public async Task A_match_that_never_was_full_late_should_be_cancelled_by_the_captain_until_the_start()
    {
        var match = await _harness.MatchAsync();
        var players = await _harness.FillAsync(match);
        await JsonOf(await LeaveAsync(players[0], match));
        _harness.Clock.SetUtcNow(match.Start.AddHours(-4));

        TextOf((await ViewAsync(match.Captain, match)).GetProperty("me"), "canCancel").ShouldBe("True");
        (await CancelAsync(match.Captain, match)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    // ---- the deadline after leaving (conflict 14) ----

    [Theory]
    [InlineData(2, "Active")]
    [InlineData(3, "Cancelled")]
    public async Task A_match_that_was_full_late_should_go_on_with_at_most_two_empty_places(int leavers, string status)
    {
        var match = await _harness.MatchAsync();
        var players = await _harness.FillAsync(match);
        _harness.Clock.SetUtcNow(match.Start.AddHours(-10));
        foreach (var leaver in players.Take(leavers))
        {
            (await IsLateAsync(leaver, match)).ShouldBeTrue();
        }

        _harness.Clock.SetUtcNow(match.Start.AddHours(-3).AddMinutes(1));
        await _harness.GatheringEndedAsync(match);

        TextOf(await ViewAsync(match.Captain, match), "status").ShouldBe(status);
        if (status == "Active")
        {
            await _harness.WaitForBookingAsync(match.BookingId, "Confirmed");
            (await CodeOf(await JoinAsync(await _harness.PlayerAsync(), match))).ShouldBe("OK", "the places stay open");
        }
        else
        {
            await _harness.WaitForBookingAsync(match.BookingId, "Cancelled");
        }
    }

    [Fact]
    public async Task A_match_that_was_full_only_in_the_free_time_should_be_cancelled_for_one_empty_place()
    {
        var match = await _harness.MatchAsync();
        var players = await _harness.FillAsync(match);
        await JsonOf(await LeaveAsync(players[0], match));
        _harness.Clock.SetUtcNow(match.Start.AddHours(-3).AddMinutes(1));

        await _harness.GatheringEndedAsync(match);

        TextOf(await ViewAsync(match.Captain, match), "cancelReason").ShouldBe("NotGathered");
    }

    [Fact]
    public async Task Removing_players_should_not_let_the_captain_get_out_of_a_match_that_was_full_late()
    {
        var match = await _harness.MatchAsync();
        var players = await _harness.FillAsync(match);
        _harness.Clock.SetUtcNow(match.Start.AddHours(-10));
        foreach (var player in players.Take(4))
        {
            (await RemoveAsync(match.Captain, match, player)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        _harness.Clock.SetUtcNow(match.Start.AddHours(-3).AddMinutes(1));
        await _harness.GatheringEndedAsync(match);

        TextOf(await ViewAsync(match.Captain, match), "status").ShouldBe("Active");
    }

    // ---- what other modules hear ----

    [Fact]
    public async Task Every_place_taken_and_given_up_should_be_told_once()
    {
        var match = await _harness.MatchAsync();
        var friend = await _harness.PlayerAsync();
        await _harness.MakeFriendsAsync(match.Captain, friend);
        var (leaver, removed) = (await JoinedAsync(match), await JoinedAsync(match));
        await WriteInAsync(match, friend);
        await JsonOf(await LeaveAsync(leaver, match));
        await JsonOf(await LeaveAsync(leaver, match));
        await RemoveAsync(match.Captain, match, removed);
        await CancelAsync(match.Captain, match);

        (await SeatEventsHandler.WaitForAsync(match.Id, 8)).ShouldBe(
            [
                (match.Captain.Id, "Captain"), (leaver.Id, "Join"), (removed.Id, "Join"), (friend.Id, "WrittenIn"),
                (leaver.Id, "Left"), (removed.Id, "Removed"), (match.Captain.Id, "Cancelled"), (friend.Id, "Cancelled"),
            ],
            ignoreOrder: true);
    }

    // ---- races ----

    [Fact]
    public async Task Leave_against_cancel_should_end_in_one_clear_state_in_10_rounds()
    {
        for (var round = 0; round < 10; round++)
        {
            var match = await _harness.MatchAsync(start: _harness.Now.AddDays(3));
            var player = await JoinedAsync(match);

            var leave = LeaveAsync(player, match);
            var cancel = CancelAsync(match.Captain, match);
            var answers = (await CodeOf(await leave), await CodeOf(await cancel));

            var seat = await _harness.ScalarAsync<string>(
                $"SELECT status FROM matches.seats WHERE match_id = '{match.Id}' AND player_id = '{player.Id}'");
            (answers.Item1, answers.Item2, seat).ShouldBeOneOf(
                ("OK", "NoContent", "Left"), ("Matches.NotActive", "NoContent", "Released"), ("OK", "NoContent", "Released"));
            (await _harness.TakenAsync(match)).ShouldBe(0);
        }
    }

    [Fact]
    public async Task The_last_place_should_never_be_lost_or_doubled_when_one_leaves_and_others_join_in_5_rounds()
    {
        for (var round = 0; round < 5; round++)
        {
            var match = await _harness.MatchAsync(start: _harness.Now.AddDays(3));
            var players = await _harness.FillAsync(match);
            var waiting = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => _harness.PlayerAsync()));

            var leave = LeaveAsync(players[0], match);
            var joins = await Task.WhenAll(waiting.Select(async p => await CodeOf(await JoinAsync(p, match))));
            (await leave).StatusCode.ShouldBe(HttpStatusCode.OK);

            joins.Count(a => a == "OK").ShouldBeLessThanOrEqualTo(1);
            joins.ShouldAllBe(a => a == "OK" || a == "Matches.MatchFull");
            (await _harness.TakenAsync(match)).ShouldBe(9 + joins.Count(a => a == "OK"));
        }
    }

    // ---- helpers ----

    private async Task<TestPlayer> JoinedAsync(TestMatch match)
    {
        var player = await _harness.PlayerAsync();
        await JsonOf(await JoinAsync(player, match));
        return player;
    }

    private static async Task<bool> IsLateAsync(TestPlayer player, TestMatch match) =>
        (await JsonOf(await LeaveAsync(player, match))).GetProperty("isLate").GetBoolean();

    /// <summary>The player in the place that this one left too late, or an empty id.</summary>
    private Task<Guid> ReplacedByAsync(TestMatch match, TestPlayer leaver) => _harness.ScalarAsync<Guid>($"""
        SELECT coalesce(next.player_id, '{Guid.Empty}') FROM matches.seats s LEFT JOIN matches.seats next ON next.id = s.replaced_by_seat_id
        WHERE s.match_id = '{match.Id}' AND s.player_id = '{leaver.Id}' AND s.is_late
        """);
}
