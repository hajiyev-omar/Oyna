using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Access;
using Access.Contracts;
using Common.Identity;
using IntegrationTests.Matches;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using static IntegrationTests.Access.AccessHarness;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Access;

/// <summary>A-08 and A-16: what a block does to matches, who counts as a no-show, and the automatic block.</summary>
[Collection(PostgresCollection.Name)]
public sealed class BlocksAndNoShowsTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Users = "/api/v1/admin/users";

    private readonly AccessHarness _harness = new(postgres);
    private TestStaff _staff = null!;
    private Guid _adminId;
    private HttpClient _admin = null!;

    private DateTimeOffset Now => _harness.Matches.Now;

    public async Task InitializeAsync()
    {
        await _harness.InitializeAsync();
        _staff = await _harness.StaffAsync();
        (_adminId, _) = await _harness.UserAsync();
        await _harness.Matches.ExecuteAsync($"INSERT INTO identity.user_roles (user_id, role) VALUES ('{_adminId}', 'Admin')");
        _admin = _harness.Matches.Api.ClientFor(_adminId, Roles.Admin);
    }

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    // ---- blocks ----

    [Fact]
    public async Task A_block_should_free_only_the_places_in_matches_that_start_before_it_ends()
    {
        var player = await UserPlayerAsync();
        var soon = await _harness.MatchAtAsync(Now.AddDays(3), player);
        var asked = await _harness.Matches.MatchAsync(start: Now.AddDays(4), access: "OpenByRequest");
        (await JoinAsync(player, asked)).IsSuccessStatusCode.ShouldBeTrue();
        var later = await _harness.MatchAtAsync(Now.AddDays(10), player);
        (await CardAsync(player)).GetProperty("upcomingMatches").EnumerateArray()
            .Select(m => (m.GetProperty("id").GetGuid(), TextOf(m, "complexName"), TextOf(m, "isCaptain")))
            .ShouldBe([(soon.Id, "Test Arena", "False"), (later.Id, "Test Arena", "False")]);

        await BlockAsync(player, days: 7);

        await SeatShouldBeAsync(soon, player, "Blocked");
        TextOf((await TicketViewAsync(player, soon, "Revoked")).GetProperty("revoked"), "reason").ShouldBe("Blocked");
        (await SeatAsync(later, player)).ShouldBe("Taken");
        (await _harness.Matches.ScalarAsync<long>($"SELECT count(*) FROM matches.open_joins WHERE player_id = '{player.Id}'")).ShouldBe(0);
        await ShouldFailAsync(await JoinAsync(player, soon), HttpStatusCode.Conflict, "Matches.PlayerBlocked");
    }

    [Fact]
    public async Task A_kept_player_should_still_be_let_in()
    {
        var player = await UserPlayerAsync();
        var match = await _harness.MatchAsync(player);

        await BlockAsync(player, matches: "Keep");
        _harness.OpenEntry(match);
        await _harness.EnterAsync(_staff, player, match);

        (await SeatAsync(match, player)).ShouldBe("Taken");
        (await _harness.EntriesAsync(match, player)).ShouldBe(1);
    }

    [Fact]
    public async Task The_choice_should_be_a_known_word()
    {
        var player = await UserPlayerAsync();

        foreach (var wrong in new[] { "keep", "1", "" })
        {
            var response = await _admin.PostAsJsonAsync($"{Users}/{player.Id}/block", new { reason = "Rude", matches = wrong });
            await ShouldFailAsync(response, HttpStatusCode.BadRequest, "Validation.Matches");
        }
    }

    [Fact]
    public async Task The_match_of_a_blocked_captain_should_go_to_who_joined_first_or_be_cancelled()
    {
        var captain = await UserPlayerAsync();
        var (first, second) = (await _harness.PlayerAsync(), await _harness.PlayerAsync());
        var shared = await _harness.Matches.MatchAsync(captain);
        await JsonOf(await JoinAsync(first, shared));
        _harness.Matches.Clock.Advance(TimeSpan.FromMinutes(1));
        await JsonOf(await JoinAsync(second, shared));
        var alone = await _harness.Matches.MatchAsync(captain, Now.AddDays(6));

        await BlockAsync(captain);

        await SeatShouldBeAsync(shared, captain, "Blocked");
        (await _harness.Matches.ScalarAsync<Guid>($"SELECT captain_id FROM matches.matches WHERE id = '{shared.Id}'")).ShouldBe(first.Id);
        await _harness.Matches.WaitForBookingAsync(alone.BookingId, "Cancelled");
        (await _harness.Matches.ScalarAsync<string>($"SELECT status || cancel_reason FROM matches.matches WHERE id = '{alone.Id}'"))
            .ShouldBe("CancelledByAdmin");
    }

    [Fact]
    public async Task Nobody_should_bring_a_blocked_player_into_a_match_before_the_block_ends()
    {
        var player = await UserPlayerAsync();
        var soon = await _harness.Matches.MatchAsync(start: Now.AddDays(3), access: "OpenByRequest");
        var later = await _harness.Matches.MatchAsync(start: Now.AddDays(9), access: "OpenByRequest");
        await JoinAsync(player, soon);
        await JoinAsync(player, later);
        await BlockAsync(player, days: 7, matches: "Keep");

        await ShouldFailAsync(await AcceptAsync(soon), HttpStatusCode.Conflict, "Matches.PlayerBlocked");
        (await AcceptAsync(later)).IsSuccessStatusCode.ShouldBeTrue();

        Task<HttpResponseMessage> AcceptAsync(TestMatch match) =>
            match.Captain.Http.PostAsync($"{MatchesUrl}/{match.Id}/requests/{player.Id}/accept", null);
    }

    [Fact]
    public async Task A_player_on_the_field_should_keep_the_place()
    {
        var player = await UserPlayerAsync();
        var match = await _harness.MatchAsync(player);
        var other = await _harness.Matches.MatchAsync(start: Now.AddDays(7));
        await JsonOf(await JoinAsync(player, other));
        _harness.OpenEntry(match);
        await _harness.EnterAsync(_staff, player, match);

        await BlockAsync(player);

        await SeatShouldBeAsync(other, player, "Blocked");
        (await SeatAsync(match, player)).ShouldBe("Taken");
    }

    [Fact]
    public async Task Joining_against_a_block_should_never_leave_a_place_in_8_rounds()
    {
        var match = await _harness.Matches.MatchAsync();
        for (var round = 0; round < 8; round++)
        {
            var player = await UserPlayerAsync();

            await Task.WhenAll(Task.Run(() => JoinAsync(player, match)), Task.Run(() => BlockAsync(player)));

            for (var i = 0; i < 400 && await SeatAsync(match, player) == "Taken"; i++)
            {
                await Task.Delay(25);
            }

            (await SeatAsync(match, player)).ShouldNotBe("Taken");
        }
    }

    // ---- no-shows ----

    [Fact]
    public async Task Only_a_player_who_had_a_place_and_did_not_come_should_be_a_no_show()
    {
        var (missing, came, left, friend, kept) = (
            await UserPlayerAsync(), await _harness.PlayerAsync(), await _harness.PlayerAsync(), await _harness.PlayerAsync(),
            await UserPlayerAsync());
        var match = await _harness.MatchAsync(missing, came, left, kept);
        await _harness.Matches.MakeFriendsAsync(match.Captain, friend);
        (await WriteInAsync(match, friend)).IsSuccessStatusCode.ShouldBeTrue();
        await JsonOf(await LeaveAsync(left, match));
        await BlockAsync(kept, matches: "Keep");
        _harness.OpenEntry(match);
        await _harness.EnterAsync(_staff, came, match);
        await _harness.EnterAsync(_staff, match.Captain, match);

        await FinishAsync(match);
        await CheckAsync(match);
        await CheckAsync(match);

        (await _harness.Matches.ScalarAsync<string>($"SELECT string_agg(player_id::text, ',') FROM access.no_shows WHERE match_id = '{match.Id}'"))
            .ShouldBe(missing.Id.ToString());
    }

    [Fact]
    public async Task A_match_that_was_not_scanned_or_was_cancelled_should_have_no_no_shows()
    {
        var match = await _harness.MatchAsync(await _harness.PlayerAsync());
        var cancelled = await _harness.MatchAtAsync(Now.AddDays(6));
        await CancelAsync(cancelled.Captain, cancelled);
        await FinishAsync(match);

        await CheckAsync(match);
        await CheckAsync(cancelled);

        (await _harness.Matches.ScalarAsync<long>(
            $"SELECT count(*) FROM access.no_shows WHERE match_id IN ('{match.Id}', '{cancelled.Id}')")).ShouldBe(0);
    }

    [Fact]
    public async Task The_end_of_a_match_should_start_the_timer_for_6_hours_later()
    {
        var match = await _harness.MatchAsync();
        await FinishAsync(match);

        var due = await _harness.Matches.ScalarAsync<DateTime>($"""
            SELECT execution_time FROM wolverine.wolverine_incoming_envelopes
            WHERE status = 'Scheduled' AND message_type LIKE '%NoShowCheck' AND position('{match.BookingId}'::bytea IN body) > 0
            """);

        new DateTimeOffset(due, TimeSpan.Zero).ShouldBe(match.Start.AddHours(7));
    }

    [Fact]
    public async Task Three_no_shows_in_30_days_should_block_for_7_days_and_count_once()
    {
        var player = await UserPlayerAsync();
        await NoShowsAsync(player, 1, daysAgo: 31);
        await NoShowsAsync(player, 1, daysAgo: 20);
        var future = await _harness.MatchAtAsync(Now.AddDays(8), player);

        await MissAsync(player);
        (await AskedForBlocksAsync(player)).ShouldBe(0, "two in 30 days, the third is older");
        var last = await MissAsync(player);

        var block = await WaitForBlockAsync(player);
        (block.GetProperty("noShows").GetInt32(), block.GetProperty("until").GetDateTimeOffset()).ShouldBe((3, Now.AddDays(7)));
        await SeatShouldBeAsync(future, player, "Blocked");
        var line = (await JsonOf(await _admin.GetAsync($"{Users}/{player.Id}/actions"))).GetProperty("items").EnumerateArray().ShouldHaveSingleItem();
        (TextOf(line, "action"), line.GetProperty("admin").ValueKind).ShouldBe(("Blocked", JsonValueKind.Null));
        var refused = await (await player.Http.GetAsync("/api/v1/auth/me")).Content.ReadFromJsonAsync<JsonElement>();
        (TextOf(refused, "code"), TextOf(refused, "noShows")).ShouldBe(("Identity.UserBlocked", "3"));

        await _admin.PostAsJsonAsync($"{Users}/{player.Id}/unblock", new { reason = "Was ill" });
        await CheckAsync(last);
        await MissAsync(player);
        (await _harness.Matches.ScalarAsync<long>(
            $"SELECT count(*) FROM access.no_shows WHERE player_id = '{player.Id}' AND block_id IS NOT NULL")).ShouldBe(3, "the new one waits for two more");
    }

    [Fact]
    public async Task Parallel_and_repeated_checks_should_block_once()
    {
        var player = await UserPlayerAsync();
        await NoShowsAsync(player, 2, daysAgo: 5);
        var other = await UserPlayerAsync();
        await NoShowsAsync(other, 2, daysAgo: 5);
        var match = await PlayedWithoutAsync(player, other);

        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => CheckAsync(match))));

        await WaitForBlockAsync(player);
        await WaitForBlockAsync(other);
        (await AskedForBlocksAsync(player)).ShouldBe(1);
        (await _harness.Matches.ScalarAsync<long>($"SELECT count(*) FROM identity.admin_actions WHERE user_id = '{player.Id}'")).ShouldBe(1);
    }

    [Fact]
    public async Task The_automatic_block_should_not_shorten_a_longer_one_or_touch_an_admin()
    {
        var player = await UserPlayerAsync();
        await BlockAsync(player, days: 30);
        var until = (await BlockOfAsync(player)).GetProperty("until").GetDateTimeOffset();
        var shorter = await UserPlayerAsync();
        await BlockAsync(shorter, days: 2);
        var limit = new NoShowLimitReachedV1(Guid.NewGuid(), Now, 1, player.Id, 3);

        await _harness.Matches.SendAsync(limit);
        await _harness.Matches.SendAsync(limit with { EventId = Guid.NewGuid(), PlayerId = _adminId });
        await _harness.Matches.SendAsync(limit with { EventId = Guid.NewGuid(), PlayerId = Guid.NewGuid() });
        var longer = limit with { EventId = Guid.NewGuid(), PlayerId = shorter.Id };
        await _harness.Matches.SendAsync(longer);
        var ends = (await BlockOfAsync(shorter)).GetProperty("until").GetDateTimeOffset();
        _harness.Matches.Clock.Advance(TimeSpan.FromDays(1));
        await _harness.Matches.SendAsync(longer);

        var block = await BlockOfAsync(player);
        (block.GetProperty("until").GetDateTimeOffset(), block.GetProperty("noShows").ValueKind).ShouldBe((until, JsonValueKind.Null));
        (await _harness.Matches.ScalarAsync<string>($"SELECT status FROM identity.users WHERE id = '{_adminId}'")).ShouldBe("Active");
        (await BlockOfAsync(shorter)).GetProperty("until").GetDateTimeOffset().ShouldBe(ends, "the same event twice");
        ends.ShouldBe(Now.AddDays(6));
    }

    [Fact]
    public async Task An_entry_that_comes_after_the_check_should_take_the_no_show_away()
    {
        var player = await UserPlayerAsync();
        var match = await PlayedWithoutAsync(player);
        await CheckAsync(match);
        await NoShowsAsync(player, 1, daysAgo: 3);

        await JsonOf(await _staff.Http.PostAsJsonAsync($"{Scanner}/offline-entries", new
        {
            complexId = _harness.Complex.Id,
            entries = new[] { new { requestId = Guid.NewGuid(), matchId = match.Id, playerId = player.Id, enteredAt = match.Start, reason = "PhoneOff" } },
        }));

        (await _harness.Matches.ScalarAsync<long>(
            $"SELECT count(*) FROM access.no_shows WHERE match_id = '{match.Id}' AND voided_at IS NOT NULL")).ShouldBe(1);
        await MissAsync(player);
        (await AskedForBlocksAsync(player)).ShouldBe(0, "two count, not three");
    }

    [Fact]
    public async Task Other_modules_should_read_the_entries_and_the_no_shows_of_a_match()
    {
        var (missing, byHand) = (await _harness.PlayerAsync(), await _harness.PlayerAsync());
        var match = await _harness.MatchAsync(missing, byHand);
        _harness.OpenEntry(match);
        await _harness.EnterAsync(_staff, match.Captain, match);
        _harness.Matches.Clock.Advance(TimeSpan.FromMinutes(1));
        (await ByHandAsync(_staff, byHand, match)).IsSuccessStatusCode.ShouldBeTrue();
        await ScanAsync(match.Captain, match);   // entering again is not an entry
        await FinishAsync(match);
        await CheckAsync(match);
        await using var scope = _harness.Matches.Api.Services.CreateAsyncScope();
        var facade = scope.ServiceProvider.GetRequiredService<IAccessQueries>();
        var unknown = Guid.NewGuid();

        var attendance = await facade.GetAttendanceAsync([match.Id, unknown], default);

        attendance[match.Id].Entries.Select(e => (e.PlayerId, e.Method, e.ManualReason, e.IsOffline, e.StaffName)).ShouldBe(
            [(match.Captain.Id, "Qr", null, false, "Vüqar"), (byHand.Id, "Manual", "PhoneOff", false, "Vüqar")]);
        attendance[match.Id].NoShows.ShouldBe([missing.Id]);
        (attendance[unknown].Entries.Count, attendance[unknown].NoShows.Count).ShouldBe((0, 0));
        (await facade.GetNoShowsOfAsync(missing.Id, default)).ShouldBe([new PlayerNoShow(match.Id, match.Start)]);
        (await facade.GetNoShowsOfAsync(byHand.Id, default)).ShouldBeEmpty();
        return;

        Task<HttpResponseMessage> ScanAsync(TestPlayer player, TestMatch where) => _harness.ScanAsync(_staff, player, where);
    }

    // ---- helpers ----

    /// <summary>A player with an account: only an account can be blocked.</summary>
    private async Task<TestPlayer> UserPlayerAsync()
    {
        var player = await _harness.PlayerAsync();
        await _harness.UserAsync(player.Id);
        return player;
    }

    private async Task BlockAsync(TestPlayer player, int? days = null, string matches = "Remove") =>
        (await _admin.PostAsJsonAsync($"{Users}/{player.Id}/block", new { reason = "Rude", days, matches }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

    private async Task<JsonElement> CardAsync(TestPlayer player) => await JsonOf(await _admin.GetAsync($"{Users}/{player.Id}"));

    private async Task<JsonElement> BlockOfAsync(TestPlayer player) => (await CardAsync(player)).GetProperty("block");

    /// <summary>Saved together with the event, so nothing has to be waited for.</summary>
    private Task<long> AskedForBlocksAsync(TestPlayer player) => _harness.Matches.ScalarAsync<long>(
        $"SELECT count(DISTINCT block_id) FROM access.no_shows WHERE player_id = '{player.Id}'");

    private async Task<JsonElement> WaitForBlockAsync(TestPlayer player)
    {
        for (var i = 0; i < 400; i++)
        {
            if (await BlockOfAsync(player) is { ValueKind: JsonValueKind.Object } block)
            {
                return block;
            }

            await Task.Delay(25);
        }

        throw new ShouldAssertException("The player is not blocked.");
    }

    private Task<string> SeatAsync(TestMatch match, TestPlayer player) => _harness.Matches.ScalarAsync<string>(
        $"SELECT coalesce((SELECT status FROM matches.seats WHERE match_id = '{match.Id}' AND player_id = '{player.Id}' ORDER BY created_at DESC LIMIT 1), 'None')");

    private async Task SeatShouldBeAsync(TestMatch match, TestPlayer player, string status)
    {
        for (var i = 0; i < 400 && await SeatAsync(match, player) != status; i++)
        {
            await Task.Delay(25);
        }

        (await SeatAsync(match, player)).ShouldBe(status);
    }

    /// <summary>The booking ends, and with it the match.</summary>
    private async Task FinishAsync(TestMatch match)
    {
        _harness.Matches.Clock.SetUtcNow(match.Start.AddHours(1).AddMinutes(1));
        await _harness.Matches.BookingEndedAsync(match);
        for (var i = 0; i < 400; i++)
        {
            if (await _harness.Matches.ScalarAsync<long>($"""
                    SELECT count(*) FROM wolverine.wolverine_incoming_envelopes
                    WHERE status = 'Scheduled' AND message_type LIKE '%NoShowCheck' AND position('{match.BookingId}'::bytea IN body) > 0
                    """) > 0)
            {
                return;
            }

            await Task.Delay(25);
        }

        throw new ShouldAssertException("No timer after the end of the match.");
    }

    private Task CheckAsync(TestMatch match) => _harness.Matches.SendAsync(new AccessModule.NoShowCheck(match.BookingId));

    /// <summary>A match that is over; only the captain was let in.</summary>
    private async Task<TestMatch> PlayedWithoutAsync(params TestPlayer[] players)
    {
        var match = await _harness.MatchAtAsync(Now.AddDays(1), players);
        _harness.OpenEntry(match);
        await _harness.EnterAsync(_staff, match.Captain, match);
        await FinishAsync(match);
        return match;
    }

    private async Task<TestMatch> MissAsync(TestPlayer player)
    {
        var match = await PlayedWithoutAsync(player);
        await CheckAsync(match);
        return match;
    }

    private async Task NoShowsAsync(TestPlayer player, int count, int daysAgo)
    {
        for (var i = 0; i < count; i++)
        {
            await _harness.Matches.ExecuteAsync($"""
                INSERT INTO access.no_shows (match_id, player_id, starts_at, recorded_at)
                VALUES ('{Guid.NewGuid()}', '{player.Id}', '{Now.AddDays(-daysAgo):O}', '{Now.AddDays(-daysAgo):O}')
                """);
        }
    }
}
