using System.Net.Http.Json;
using System.Text.Json;
using Access;
using IntegrationTests.Access;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;
using static IntegrationTests.Matches.ResultHarness;

namespace IntegrationTests.Matches;

/// <summary>F21, F43 to F46: what a final result does to the ratings, once per match.</summary>
[Collection(PostgresCollection.Name)]
public sealed class RatingTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly ResultHarness _harness = new(postgres);

    public Task InitializeAsync() => _harness.InitializeAsync();

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    [Fact]
    public async Task The_winners_should_gain_what_the_losers_lose_and_see_it()
    {
        var match = await _harness.PlayedAsync();
        await AgreeAsync(match);
        (await ResultAsync(match.A[0], match)).GetProperty("ratingChange").ValueKind.ShouldBe(JsonValueKind.Null);

        await _harness.FinalizeAsync(match);

        var lines = await _harness.RatingLinesAsync(match.Id, 4);
        match.A.ShouldAllBe(p => lines[p.Id] == "Match 12");
        match.B.ShouldAllBe(p => lines[p.Id] == "Match -12");
        (await _harness.RatingAsync(match.A[0]), await _harness.RatingAsync(match.B[1])).ShouldBe((1512, 1488));
        (await ResultAsync(match.A[0], match)).GetProperty("ratingChange").GetRawText()
            .ShouldBe("""{"kind":"Match","delta":12,"before":1500,"after":1512,"isNew":false}""");
        var me = (await JsonOf(await match.B[0].Http.GetAsync("/api/v1/players/rating"))).GetProperty("me");
        (TextOf(me, "rating"), TextOf(me, "monthChange")).ShouldBe(("1488", "-12"));
    }

    [Fact]
    public async Task Entries_by_hand_should_count_in_the_number_but_not_change()
    {
        var match = await _harness.PlayedAsync(entered: m => [m.A[0], m.B[0], m.B[1]]);
        await _harness.EnterAsync(match.Match, match.A[1], "Manual");
        await AgreeAsync(match);

        await _harness.FinalizeAsync(match);

        (await _harness.RatingLinesAsync(match.Id, 3)).Keys.ShouldBe(
            [match.A[0].Id, match.B[0].Id, match.B[1].Id], ignoreOrder: true);
    }

    [Fact]
    public async Task An_entry_from_a_phone_without_internet_should_count_when_it_comes_after_the_score()
    {
        var match = await _harness.PlayedAsync(
            entered: m => [m.A[0], m.A[1], m.B[0]], sideB: [await _harness.Access.PlayerAsync(), await _harness.Access.PlayerAsync()]);
        await AgreeAsync(match);
        var ticket = await AccessHarness.TicketAsync(match.B[1], match.Match);
        _harness.Matches.Clock.Advance(TimeSpan.FromHours(10));
        await JsonOf(await _harness.Staff.Http.PostAsJsonAsync($"{AccessHarness.Scanner}/offline-entries", new
        {
            complexId = _harness.Access.Complex.Id,
            entries = new[]
            {
                new
                {
                    requestId = Guid.NewGuid(), matchId = match.Id, playerId = match.B[1].Id,
                    enteredAt = match.Match.Start, code = ticket.CodeAt(match.Match.Start),
                },
            },
        }));

        await _harness.FinalizeAsync(match);

        (await _harness.RatingLinesAsync(match.Id, 4))[match.B[1].Id].ShouldBe("Match -12");
    }

    [Fact]
    public async Task Leaving_late_and_not_coming_should_cost_20_and_unequal_sides_should_change_nothing()
    {
        var match = await _harness.SplitAsync(perSide: 3);
        var (late, missing) = (match.A[2], match.B[2]);
        await JsonOf(await LeaveAsync(late, match.Match));
        foreach (var player in new[] { match.A[0], match.A[1], match.B[0] })
        {
            await _harness.EnterAsync(match.Match, player);
        }

        await _harness.FinishAsync(match.Match);
        await _harness.Matches.SendAsync(new AccessModule.NoShowCheck(match.Match.BookingId));
        await AgreeAsync(match);

        await _harness.FinalizeAsync(match);

        var lines = await _harness.RatingLinesAsync(match.Id, 3);
        (lines[late.Id], lines[missing.Id], lines[match.B[1].Id]).ShouldBe(("LateLeave -20", "NoShow -20", "NoShow -20"));
        (await ResultAsync(missing, match)).GetProperty("ratingChange").GetRawText()
            .ShouldBe("""{"kind":"NoShow","delta":-20,"before":1500,"after":1480,"isNew":false}""");
        (await _harness.Matches.ScalarAsync<int>($"SELECT rated_matches FROM players.players WHERE id = '{late.Id}'")).ShouldBe(10);
    }

    [Fact]
    public async Task Penalties_should_not_need_a_result()
    {
        var match = await _harness.PlayedAsync(entered: m => [m.A[0]]);
        await _harness.Matches.SendAsync(new AccessModule.NoShowCheck(match.Match.BookingId));
        _harness.Matches.Clock.SetUtcNow(match.End.AddHours(73));

        await _harness.NoResultTimerAsync(match);

        (await _harness.RatingLinesAsync(match.Id, 3)).Values.ShouldAllBe(line => line == "NoShow -20");
    }

    [Fact]
    public async Task A_match_that_was_full_late_and_failed_should_cost_who_left_late()
    {
        var match = await _harness.Matches.MatchAsync();
        var players = await _harness.Matches.FillAsync(match);
        _harness.Matches.Clock.SetUtcNow(match.Start.AddHours(-10));
        foreach (var player in players.Take(3))
        {
            await LeaveAsync(player, match);
        }

        _harness.Matches.Clock.SetUtcNow(match.Start.AddHours(-3));
        await _harness.Matches.GatheringEndedAsync(match);

        var lines = await _harness.RatingLinesAsync(match.Id, 3);
        lines.Keys.ShouldBe(players.Take(3).Select(p => p.Id), ignoreOrder: true);
        lines.Values.ShouldAllBe(line => line == "LateLeave -20");
    }

    [Fact]
    public async Task What_a_match_did_to_a_new_player_should_stay_hidden_for_ever()
    {
        // The 10th rated match: afterwards the rating is visible, and with the change everybody could count back.
        var isNew = await _harness.Matches.PlayerAsync(rating: null);
        var match = await _harness.PlayedAsync(perSide: 1, sideA: [isNew]);
        await AgreeAsync(match);
        await _harness.FinalizeAsync(match);
        (await _harness.RatingLinesAsync(match.Id, 2)).ShouldBe(
            new Dictionary<Guid, string> { [isNew.Id] = "Match 24", [match.B[0].Id] = "Match -12" }, ignoreOrder: true);

        var me = (await JsonOf(await isNew.Http.GetAsync("/api/v1/players/rating"))).GetProperty("me");
        (TextOf(me, "rating"), TextOf(me, "monthChange")).ShouldBe(("1258", "0"));
        (await ResultAsync(isNew, match)).GetProperty("ratingChange").GetRawText()
            .ShouldBe("""{"kind":"Match","delta":null,"before":null,"after":null,"isNew":true}""");
    }

    // ---- once ----

    [Fact]
    public async Task The_same_event_many_times_should_count_once()
    {
        var match = await _harness.PlayedAsync();
        await AgreeAsync(match);
        var result = await _harness.FinalizeAsync(match);

        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() =>
            _harness.Matches.SendAsync(result with { EventId = Guid.NewGuid() }))));

        await _harness.RatingLinesAsync(match.Id, 4);
        (await _harness.RatingAsync(match.A[0])).ShouldBe(1512);
    }

    [Fact]
    public async Task Matches_with_the_same_players_should_not_block_each_other()
    {
        var match = await _harness.PlayedAsync();
        await AgreeAsync(match);
        var result = await _harness.FinalizeAsync(match);
        await _harness.RatingLinesAsync(match.Id, 4);
        var others = Enumerable.Range(0, 8).Select(i => result with
        {
            EventId = Guid.NewGuid(),
            MatchId = Guid.NewGuid(),
            // The other way round in every second match, as a deadlock would need it.
            SideA = i % 2 == 0 ? result.SideA : [.. result.SideB.Reverse()],
            SideB = i % 2 == 0 ? result.SideB : [.. result.SideA.Reverse()],
        }).ToList();

        await Task.WhenAll(others.Select(e => Task.Run(() => _harness.Matches.SendAsync(e))));

        foreach (var player in match.Everybody)
        {
            (await _harness.Matches.ScalarAsync<string>($"""
                SELECT count(*) || ' ' || (sum(delta) = max(p.rating) - 1500) FROM players.rating_changes c JOIN players.players p ON p.id = c.player_id
                WHERE c.player_id = '{player.Id}'
                """)).ShouldBe("9 true");
        }
    }
}
