using System.Net;
using System.Text.Json;
using Shouldly;
using static IntegrationTests.Matches.MatchHarness;
using static IntegrationTests.Matches.ResultHarness;

namespace IntegrationTests.Matches;

/// <summary>M-26 and M-26b: who sends the score, what two scores do, and the timers with the default times of 24 h.</summary>
[Collection(PostgresCollection.Name)]
public sealed class ScoreTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly ResultHarness _harness = new(postgres);

    public Task InitializeAsync() => _harness.InitializeAsync();

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    [Fact]
    public async Task Two_captains_who_agree_should_get_a_result_that_is_final_after_24_hours()
    {
        var match = await _harness.PlayedAsync();
        var (captainA, captainB, player) = (match.A[0], match.B[0], match.A[1]);
        (await _harness.TimersAsync("NoResult", match.Id)).ShouldBe([match.End.AddHours(72).AddMinutes(1)]);

        var first = await JsonOf(await ScoreAsync(captainA, match, 5, 3));
        TextOf(first, "status").ShouldBe("OneSubmitted");
        first.GetProperty("me").GetProperty("sentScore").GetRawText().ShouldBe("""{"scoreA":5,"scoreB":3}""");
        var seen = await ResultAsync(captainB, match);
        TextOf(seen.GetProperty("sides").GetProperty("a"), "hasSent").ShouldBe("True");
        seen.GetProperty("score").ValueKind.ShouldBe(JsonValueKind.Null, "the second captain does not see the numbers");
        (await (await GetResultAsync(captainB, match)).Content.ReadAsStringAsync()).ShouldNotContain("\"scoreA\":5");

        _harness.Matches.Clock.Advance(TimeSpan.FromHours(1));
        await JsonOf(await ScoreAsync(captainB, match, 5, 3));
        var accepted = _harness.Matches.Now;
        (await _harness.StateAsync(match)).ShouldBe("Accepted/Agreed 5:3");
        (await _harness.TimersAsync("ResultFinal", match.Id)).ShouldBe([accepted.AddHours(24).AddMinutes(1)]);
        var view = await ResultAsync(player, match);
        (TextOf(view, "enteredCount"), TextOf(view, "seatCount")).ShouldBe(("4", "4"));
        view.GetProperty("ratingAt").GetDateTimeOffset().ShouldBe(accepted.AddHours(24));

        _harness.Matches.Clock.Advance(TimeSpan.FromHours(23));
        await _harness.ResultFinalTimerAsync(match);
        (await _harness.StateAsync(match)).ShouldBe("Accepted/Agreed 5:3", "too early");
        var result = await _harness.FinalizeAsync(match);

        (await _harness.StateAsync(match)).ShouldBe("Final/Agreed 5:3");
        (result.Source, result.ScoreA, result.ScoreB, result.BookingId).ShouldBe(("Agreed", 5, 3, match.Match.BookingId));
        result.SideA.Select(p => (p.PlayerId, p.EnteredBy)).ShouldBe(match.A.Select(p => (p.Id, (string?)"Qr")), ignoreOrder: true);
        result.SideB.Select(p => p.PlayerId).ShouldBe(match.B.Select(p => p.Id), ignoreOrder: true);
    }

    [Fact]
    public async Task Different_scores_should_be_disputed_and_wait_for_people()
    {
        var match = await _harness.PlayedAsync();
        await JsonOf(await ScoreAsync(match.B[0], match, 4, 4));

        TextOf(await JsonOf(await ScoreAsync(match.A[0], match, 5, 3)), "status").ShouldBe("Disputed");

        (await _harness.StateAsync(match)).ShouldBe("Disputed");
        (await _harness.Matches.ScalarAsync<string>($"""
            SELECT kind || ' ' || first_score_a || ':' || first_score_b || ' ' || second_score_a || ':' || second_score_b
            FROM matches.disputes WHERE match_id = '{match.Id}'
            """)).ShouldBe("Score 5:3 4:4");
        _harness.Matches.Clock.Advance(TimeSpan.FromDays(9));
        await _harness.ScoreTimeoutTimerAsync(match);
        await _harness.NoResultTimerAsync(match);
        await _harness.ResultFinalTimerAsync(match);
        (await _harness.StateAsync(match)).ShouldBe("Disputed");
    }

    [Fact]
    public async Task A_silent_second_captain_should_lose_the_word_after_24_hours()
    {
        var match = await _harness.PlayedAsync();
        await JsonOf(await ScoreAsync(match.A[0], match, 2, 1));
        var until = _harness.Matches.Now.AddHours(24);
        (await _harness.TimersAsync("ScoreTimeout", match.Id)).ShouldBe([until.AddMinutes(1)]);
        await _harness.ScoreTimeoutTimerAsync(match);
        (await _harness.StateAsync(match)).ShouldBe("OneSubmitted");

        _harness.Matches.Clock.SetUtcNow(until);
        await ShouldFailAsync(await ScoreAsync(match.B[0], match, 2, 2), HttpStatusCode.Conflict, "Matches.ScoreClosed");
        await _harness.ScoreTimeoutTimerAsync(match);
        await _harness.ScoreTimeoutTimerAsync(match);

        (await _harness.StateAsync(match)).ShouldBe("Accepted/Timeout 2:1");
        (await _harness.TimersAsync("ResultFinal", match.Id)).ShouldBe([until.AddHours(24).AddMinutes(1)]);
    }

    [Fact]
    public async Task Without_a_score_for_72_hours_there_should_be_no_result()
    {
        var match = await _harness.PlayedAsync(entered: m => [m.A[0]]);
        _harness.Matches.Clock.SetUtcNow(match.End.AddHours(72));

        await _harness.NoResultTimerAsync(match);

        (await _harness.StateAsync(match)).ShouldBe("Final/NoResult");
        var result = await ResultEventsHandler.WaitForAsync(match.Id);
        (result.Source, result.ScoreA).ShouldBe(("NoResult", null));
        await ShouldFailAsync(await ScoreAsync(match.A[0], match, 1, 0), HttpStatusCode.Conflict, "Matches.ScoreClosed");
    }

    [Fact]
    public async Task The_player_who_joined_first_should_replace_a_captain_who_did_not_enter()
    {
        var match = await _harness.PlayedAsync(perSide: 3, entered: m => [m.A[2], m.A[1], m.B[0]]);
        TextOf((await ResultAsync(match.A[1], match)).GetProperty("sides").GetProperty("a").GetProperty("scorer"), "id")
            .ShouldBe(match.A[1].Id.ToString());
        await ShouldFailAsync(await ScoreAsync(match.A[0], match, 1, 0), HttpStatusCode.Forbidden, "Matches.NotScorer");
        await ShouldFailAsync(await ScoreAsync(match.A[2], match, 1, 0), HttpStatusCode.Forbidden, "Matches.NotScorer");

        (await ScoreAsync(match.A[1], match, 1, 0)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // The entry of the captain comes from a phone that was offline: the score that was sent stays.
        await _harness.EnterAsync(match.Match, match.A[0]);
        await ShouldFailAsync(await ScoreAsync(match.A[0], match, 9, 9), HttpStatusCode.Conflict, "Matches.ScoreAlreadySent");
        (await ScoreAsync(match.A[1], match, 1, 0)).StatusCode.ShouldBe(HttpStatusCode.OK, "a repeat");
    }

    [Fact]
    public async Task A_score_should_be_refused_without_a_match_that_is_over_with_sides_and_players()
    {
        var stranger = await _harness.Matches.PlayerAsync();
        var match = await _harness.SplitAsync();
        await ShouldFailAsync(await ScoreAsync(match.A[0], match, 1, 0), HttpStatusCode.Conflict, "Matches.NotOver");
        await ShouldFailAsync(await GetResultAsync(match.A[0], match), HttpStatusCode.Conflict, "Matches.NotOver");

        // Before the timer of the booking: the clock decides.
        _harness.Matches.Clock.SetUtcNow(match.End);
        await ShouldFailAsync(await ScoreAsync(match.A[0], match, 1, 0), HttpStatusCode.Conflict, "Matches.NobodyEntered");
        TextOf(await ResultAsync(match.A[0], match), "status").ShouldBe("AwaitingScores");
        await _harness.EnterAsync(match.Match, match.A[0]);
        await ShouldFailAsync(await ScoreAsync(match.A[0], match, 100, 0), HttpStatusCode.BadRequest, "Validation.ScoreA");
        await ShouldFailAsync(await ScoreAsync(match.A[0], match, 0, -1), HttpStatusCode.BadRequest, "Validation.ScoreB");
        await ShouldFailAsync(await ScoreAsync(stranger, match, 1, 0), HttpStatusCode.NotFound, "Matches.MatchNotFound");
        await ShouldFailAsync(await GetResultAsync(stranger, match), HttpStatusCode.NotFound, "Matches.MatchNotFound");
        await JsonOf(await ScoreAsync(match.A[0], match, 1, 0));
        await _harness.FinishAsync(match.Match);
        (await _harness.StateAsync(match)).ShouldBe("OneSubmitted", "the end of the booking keeps the score");

        var noSides = await _harness.Matches.MatchAsync();
        await _harness.EnterAsync(noSides, noSides.Captain);
        _harness.Matches.Clock.SetUtcNow(noSides.Start.AddHours(1));
        await ShouldFailAsync(
            await ScoreAsync(noSides.Captain, new PlayedMatch(noSides, [], []), 1, 0), HttpStatusCode.Conflict, "Matches.NoSides");
        var cancelled = await _harness.Matches.MatchAsync();
        await CancelAsync(cancelled.Captain, cancelled);
        await ShouldFailAsync(
            await GetResultAsync(cancelled.Captain, new PlayedMatch(cancelled, [], [])), HttpStatusCode.Conflict, "Matches.NotActive");
    }

    // ---- races ----

    [Theory]
    [InlineData(3, "Accepted/Agreed 5:3", 0)]
    [InlineData(4, "Disputed", 1)]
    public async Task Both_captains_at_once_should_never_lose_a_score(int second, string state, long disputes)
    {
        for (var round = 0; round < 4; round++)
        {
            var match = await _harness.PlayedAsync(perSide: 1);

            var answers = await Task.WhenAll(
                Task.Run(() => ScoreAsync(match.A[0], match, 5, 3)),
                Task.Run(() => ScoreAsync(match.A[0], match, 5, 3)),
                Task.Run(() => ScoreAsync(match.B[0], match, 5, second)));

            answers.ShouldAllBe(a => a.StatusCode == HttpStatusCode.OK);
            (await _harness.StateAsync(match)).ShouldBe(state);
            (await _harness.Matches.ScalarAsync<long>($"SELECT count(*) FROM matches.disputes WHERE match_id = '{match.Id}'")).ShouldBe(disputes);
            (await _harness.Matches.ScalarAsync<long>($"SELECT count(*) FROM matches.score_reports WHERE match_id = '{match.Id}'")).ShouldBe(2);
        }
    }

    [Fact]
    public async Task The_second_score_against_the_timer_should_have_one_winner()
    {
        for (var round = 0; round < 4; round++)
        {
            var match = await _harness.PlayedAsync(perSide: 1);
            await JsonOf(await ScoreAsync(match.A[0], match, 5, 3));
            _harness.Matches.Clock.Advance(TimeSpan.FromHours(24).Subtract(TimeSpan.FromTicks(1)));

            var score = Task.Run(() => ScoreAsync(match.B[0], match, 4, 4));
            var timer = Task.Run(async () =>
            {
                _harness.Matches.Clock.Advance(TimeSpan.FromTicks(1));
                await _harness.ScoreTimeoutTimerAsync(match);
            });
            await Task.WhenAll(score, timer);

            var expected = (await score).StatusCode == HttpStatusCode.OK ? "Disputed" : "Accepted/Timeout 5:3";
            (await _harness.StateAsync(match)).ShouldBe(expected);
        }
    }

    [Fact]
    public async Task Repeated_timers_should_send_the_event_once()
    {
        var match = await _harness.PlayedAsync(perSide: 1);
        await AgreeAsync(match);
        _harness.Matches.Clock.Advance(TimeSpan.FromHours(25));

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(() => _harness.ResultFinalTimerAsync(match))));

        await ResultEventsHandler.WaitForAsync(match.Id);
        await Task.Delay(300);
        ResultEventsHandler.For(match.Id).Count.ShouldBe(1);
    }

    // ---- late leavers ----

    [Fact]
    public async Task A_match_that_was_full_late_and_failed_should_name_who_left_late()
    {
        var match = await _harness.Matches.MatchAsync();
        var players = await _harness.Matches.FillAsync(match);
        await LeaveAsync(players[0], match);   // in time
        await JsonOf(await JoinAsync(await _harness.Matches.PlayerAsync(), match));
        _harness.Matches.Clock.SetUtcNow(match.Start.AddHours(-10));
        foreach (var player in players.Skip(1).Take(4))
        {
            _harness.Matches.Clock.Advance(TimeSpan.FromSeconds(1));   // who left first is replaced first
            await LeaveAsync(player, match);
        }

        var next = await _harness.Matches.PlayerAsync();
        await JsonOf(await JoinAsync(next, match));   // the place of players[1]

        _harness.Matches.Clock.SetUtcNow(match.Start.AddHours(-3));
        await _harness.Matches.GatheringEndedAsync(match);
        await _harness.Matches.GatheringEndedAsync(match);

        var result = await ResultEventsHandler.WaitForAsync(match.Id);
        result.LateLeavers.ShouldBe(players.Skip(2).Take(3).Select(p => p.Id), ignoreOrder: true);
        (result.Source, result.SideA.Count, result.NoShows.Count).ShouldBe(("NotGathered", 0, 0));
    }

    [Fact]
    public async Task Any_other_cancelled_match_should_be_free_for_those_who_left_late()
    {
        var neverFull = await _harness.Matches.MatchAsync();
        var leaver = await _harness.Matches.PlayerAsync();
        await JsonOf(await JoinAsync(leaver, neverFull));
        var byCaptain = await _harness.Matches.MatchAsync(start: neverFull.Start.AddHours(2));
        await JsonOf(await JoinAsync(leaver, byCaptain));
        _harness.Matches.Clock.SetUtcNow(neverFull.Start.AddHours(-10));
        await JsonOf(await LeaveAsync(leaver, neverFull));
        await JsonOf(await LeaveAsync(leaver, byCaptain));

        await CancelAsync(byCaptain.Captain, byCaptain);
        _harness.Matches.Clock.SetUtcNow(neverFull.Start.AddHours(-3));
        await _harness.Matches.GatheringEndedAsync(neverFull);

        await _harness.Matches.WaitForBookingAsync(neverFull.BookingId, "Cancelled");
        await _harness.Matches.WaitForBookingAsync(byCaptain.BookingId, "Cancelled");
        ResultEventsHandler.For(neverFull.Id).ShouldBeEmpty();
        ResultEventsHandler.For(byCaptain.Id).ShouldBeEmpty();
    }
}
