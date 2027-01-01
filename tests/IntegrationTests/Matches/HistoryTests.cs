using System.Net.Http.Json;
using System.Text.Json;
using Access;
using Common.Identity;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;
using static IntegrationTests.Matches.ResultHarness;

namespace IntegrationTests.Matches;

/// <summary>What stays of a match: "Keçmiş" of M-24 for the player, A-08 for the admin.</summary>
[Collection(PostgresCollection.Name)]
public sealed class HistoryTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly ResultHarness _harness = new(postgres);
    private HttpClient _admin = null!;

    public async Task InitializeAsync()
    {
        await _harness.InitializeAsync();
        _admin = _harness.Matches.Api.ClientFor(Guid.NewGuid(), Roles.Admin);
    }

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    [Fact]
    public async Task A_past_match_should_say_what_it_waits_for_and_then_what_it_brought()
    {
        var match = await _harness.PlayedAsync();
        var (captainA, captainB, player) = (match.A[0], match.B[0], match.A[1]);
        (await PastAsync(captainA)).ShouldBe("AwaitingScores  : A   SendScore");
        (await PastAsync(player)).ShouldBe("AwaitingScores  : A   ");

        await JsonOf(await ScoreAsync(captainA, match, 5, 3));
        (await PastAsync(captainA)).ShouldBe("OneSubmitted  : A   ");
        (await PastAsync(captainB)).ShouldBe("OneSubmitted  : B   SendScore", "without the numbers of the other side");

        await JsonOf(await ScoreAsync(captainB, match, 4, 4));
        (await PastAsync(captainA)).ShouldBe("Disputed  : A   WriteStatement");
        var id = await _harness.Matches.ScalarAsync<Guid>($"SELECT id FROM matches.disputes WHERE match_id = '{match.Id}'");
        await _admin.PostAsync($"/api/v1/admin/disputes/{id}/ask", null);
        await JsonOf(await captainA.Http.PutAsJsonAsync($"/api/v1/disputes/{id}/statement", new { text = "We won" }));
        (await PastAsync(captainA)).ShouldBe("Disputed  : A   AnswerQuestion");
        await player.Http.PostAsJsonAsync($"/api/v1/disputes/{id}/answer", new { answer = "ScoreA" });
        (await PastAsync(player)).ShouldBe("Disputed  : A   ");

        await _admin.PostAsJsonAsync($"/api/v1/admin/disputes/{id}/decide", new { decision = "ScoreA", reason = "The answers" });
        (await PastAsync(captainB)).ShouldBe("Accepted Admin 5:3 B Loss  ");
        await _harness.FinalizeAsync(match);
        await _harness.RatingLinesAsync(match.Id, 4);
        (await PastAsync(captainA)).ShouldBe("Final Admin 5:3 A Win 12 ");
        (await PastAsync(captainB)).ShouldBe("Final Admin 5:3 B Loss -12 ");
    }

    [Fact]
    public async Task An_admin_should_see_matches_no_shows_late_leaves_and_complaints_of_30_days()
    {
        var user = await _harness.Matches.PlayerAsync();
        await _harness.Access.UserAsync(user.Id);
        (await HistoryAsync(user)).ShouldBe("0 0 0 | ");

        var played = await _harness.PlayedAsync(perSide: 1, sideA: [user]);
        await AgreeAsync(played);
        await JsonOf(await played.B[0].Http.PostAsJsonAsync(
            $"{MatchesUrl}/{played.Id}/disputes", new { kind = "Person", playerId = user.Id, text = "It was somebody else" }));
        (await HistoryAsync(user)).ShouldBe("1 0 1 | Complaint: Played:");
        var id = await _harness.Matches.ScalarAsync<Guid>($"SELECT id FROM matches.disputes WHERE match_id = '{played.Id}'");
        await _admin.PostAsJsonAsync($"/api/v1/admin/disputes/{id}/decide", new { decision = "Rejected", reason = "It was the user" });
        await _harness.FinalizeAsync(played);
        await _harness.RatingLinesAsync(played.Id, 2);

        var missed = await _harness.PlayedAsync(perSide: 1, sideB: [user], entered: m => [m.A[0]]);
        await _harness.Matches.SendAsync(new AccessModule.NoShowCheck(missed.Match.BookingId));
        var left = await _harness.SplitAsync(perSide: 2, sideB: [await _harness.Matches.PlayerAsync(), user]);
        await JsonOf(await LeaveAsync(user, left.Match));
        (await HistoryAsync(user)).ShouldBe("2 1 1 | NoShow: Complaint:Rejected Played:12", "the match they left is not over yet");
        await _harness.FinishAsync(left.Match);
        (await HistoryAsync(user)).ShouldBe("2 1 1 | LateLeave: NoShow: Complaint:Rejected Played:12");

        _harness.Matches.Clock.Advance(TimeSpan.FromDays(31));
        (await HistoryAsync(user)).ShouldBe("2 1 1 | ");
    }

    [Fact]
    public async Task Leaving_a_match_that_failed_should_count_only_when_it_was_full_late()
    {
        var match = await _harness.Matches.MatchAsync();
        var players = await _harness.Matches.FillAsync(match);
        _harness.Matches.Clock.SetUtcNow(match.Start.AddHours(-10));
        foreach (var player in players.Take(3))
        {
            _harness.Matches.Clock.Advance(TimeSpan.FromSeconds(1));   // who left first is replaced first
            await _harness.Access.UserAsync(player.Id);
            await LeaveAsync(player, match);
        }

        _harness.Matches.Clock.SetUtcNow(match.Start.AddHours(-9));
        await JsonOf(await JoinAsync(players[1], match));   // back: the seat of another one, but they are in
        _harness.Matches.Clock.SetUtcNow(match.Start.AddHours(-8));
        await LeaveAsync(players[3], match);
        await _harness.Access.UserAsync(players[4].Id);
        _harness.Matches.Clock.SetUtcNow(match.Start.AddHours(-3));
        await _harness.Matches.GatheringEndedAsync(match);
        var lines = await _harness.RatingLinesAsync(match.Id, 2);

        lines.ShouldNotContainKey(players[1].Id);
        (await HistoryAsync(players[1])).ShouldBe("0 0 0 | ");
        (await HistoryAsync(players[2])).ShouldBe("0 0 0 | LateLeave:-20");
        (await HistoryAsync(players[4])).ShouldBe("0 0 0 | ");
    }

    // ---- helpers ----

    /// <summary>The last match: status, source, score, side, outcome, rating change, action.</summary>
    private static async Task<string> PastAsync(TestPlayer player)
    {
        var card = (await JsonOf(await player.Http.GetAsync($"{MatchesUrl}/mine/past"))).GetProperty("items")[0];
        var result = card.GetProperty("result");
        return $"{TextOf(result, "status")} {TextOf(result, "source")} {TextOf(result, "scoreA")}:{TextOf(result, "scoreB")} "
            + $"{TextOf(result, "mySide")} {TextOf(result, "outcome")} {TextOf(result, "ratingChange")} {TextOf(card, "actionNeeded")}";
    }

    /// <summary>Matches, no-shows, complaints and the events with a rating change or a decision.</summary>
    private async Task<string> HistoryAsync(TestPlayer player)
    {
        var history = (await JsonOf(await _admin.GetAsync($"/api/v1/admin/users/{player.Id}"))).GetProperty("history");
        var events = history.GetProperty("events").EnumerateArray()
            .Select(e => $"{TextOf(e, "kind")}:{TextOf(e, "ratingChange")}{TextOf(e, "decision")}");

        // The columns of A-07 are the same numbers.
        var phone = await _harness.Matches.ScalarAsync<string>($"SELECT phone FROM identity.users WHERE id = '{player.Id}'");
        var row = (await JsonOf(await _admin.GetAsync($"/api/v1/admin/users?search={Uri.EscapeDataString(phone)}"))).GetProperty("items")[0];
        (TextOf(row, "matches"), TextOf(row, "noShows")).ShouldBe((TextOf(history, "matches"), TextOf(history, "noShows")));
        return $"{TextOf(history, "matches")} {TextOf(history, "noShows")} {TextOf(history, "complaints")} | {string.Join(' ', events)}";
    }
}
