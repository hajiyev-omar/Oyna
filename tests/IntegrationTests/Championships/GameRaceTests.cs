using System.Text.Json;
using Npgsql;
using Shouldly;
using static IntegrationTests.Championships.ChampionshipHarness;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Championships;

/// <summary>Two admins at the same moment, and what the database refuses by itself.</summary>
[Collection(PostgresCollection.Name)]
public sealed class GameRaceTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const int Rounds = 8;

    private static readonly (string, object?)[] PlayOff = [("system", "PlayOff"), ("places", 4)];

    private readonly ChampionshipHarness _harness = new(postgres);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    private DateTimeOffset At(int hours) => _harness.Clock.GetUtcNow().AddHours(hours);

    [Fact]
    public async Task One_hour_should_go_to_one_of_two_games()
    {
        var id = await _harness.RunningAsync(await _harness.TeamsAsync(4), PlayOff);
        Guid[] games = [.. (await _harness.GamesAsync(id)).Take(2).Select(IdOf)];
        for (var round = 0; round < Rounds; round++)
        {
            var (field, at) = (Guid.NewGuid(), At(1 + round));

            var codes = await Task.WhenAll(games.Select(async g => await CodeOf(await _harness.PlanAsync(id, g, field, at))));

            codes.ShouldAllBe(c => c == "Accepted" || c == "Championships.SlotTaken");
            JsonElement[] settled = [await _harness.SettledAsync(id, 1), await _harness.SettledAsync(id, 2)];
            settled.Count(g => HasSlot(g, field)).ShouldBe(1);
            var loser = settled.Single(g => !HasSlot(g, field));
            (codes.Contains("Championships.SlotTaken") || TextOf(loser, "slotProblem") == "SlotTaken").ShouldBeTrue();
            (await _harness.BookingsAsync(field)).ShouldBe("Championship Confirmed");
        }
    }

    [Fact]
    public async Task One_team_should_get_one_hour_in_two_championships()
    {
        var teams = await _harness.TeamsAsync(4);
        var (first, second) = (await _harness.FormedAsync(teams, PlayOff), await _harness.FormedAsync(teams, PlayOff));
        await _harness.StartAsync(first);
        await _harness.StartAsync(second);
        (Guid Id, Guid Game)[] games = [(first, IdOf(await _harness.GameAsync(first, 1))), (second, IdOf(await _harness.GameAsync(second, 1)))];
        for (var round = 0; round < Rounds; round++)
        {
            var at = At(1 + (2 * round));

            var codes = await Task.WhenAll(games.Select(async g => await CodeOf(await _harness.PlanAsync(g.Id, g.Game, Guid.NewGuid(), at))));

            codes.ShouldBe(["Accepted", "Championships.TeamBusy"], ignoreOrder: true);
            await _harness.SettledAsync(first, 1);
            await _harness.SettledAsync(second, 1);
        }
    }

    [Fact]
    public async Task One_team_should_get_one_hour_in_one_championship()
    {
        var teams = await _harness.TeamsAsync(3);
        var id = await _harness.RunningAsync(teams, ("system", "League"), ("places", 3));
        Guid[] games = [.. (await _harness.GamesAsync(id)).Select(IdOf)];
        for (var round = 0; round < Rounds; round++)
        {
            var at = At(1 + (2 * round));

            var codes = await Task.WhenAll(games.Select(async g => await CodeOf(await _harness.PlanAsync(id, g, Guid.NewGuid(), at))));

            // Any two of the three games share a team.
            codes.ShouldBe(["Accepted", "Championships.TeamBusy", "Championships.TeamBusy"], ignoreOrder: true);
            foreach (var number in new[] { 1, 2, 3 })
            {
                await _harness.SettledAsync(id, number);
            }
        }
    }

    [Fact]
    public async Task A_move_against_taking_the_time_away_should_end_in_one_state()
    {
        var id = await _harness.RunningAsync(await _harness.TeamsAsync(4), PlayOff);
        var game = IdOf(await _harness.GameAsync(id, 1));
        for (var round = 0; round < Rounds; round++)
        {
            var (old, moved) = (await _harness.PlannedAsync(id, 1, At(1 + round)), Guid.NewGuid());

            var moving = _harness.PlanAsync(id, game, moved, At(2 + round));
            var clearing = _harness.ClearAsync(id, game);
            (await CodeOf(await moving)).ShouldBe("Accepted");
            (await CodeOf(await clearing)).ShouldBe("OK");

            // Whoever came last: the hour of the game is the booked one, and nothing else is.
            var settled = await _harness.SettledAsync(id, 1);
            (await _harness.BookingsAsync(old, "Championship Cancelled")).ShouldBe("Championship Cancelled");
            var expected = HasSlot(settled, moved) ? ["Championship Confirmed"] : new[] { string.Empty, "Championship Cancelled" };
            await Task.Delay(100);
            expected.ShouldContain(await _harness.BookingsAsync(moved));
            await JsonOf(await _harness.ClearAsync(id, game));
        }
    }

    [Fact]
    public async Task Two_admins_with_two_scores_should_leave_one()
    {
        var teams = await _harness.TeamsAsync(4);
        for (var round = 0; round < Rounds; round++)
        {
            var id = await _harness.RunningAsync(teams, PlayOff);
            await _harness.PlannedAsync(id, 1, At(1));
            _harness.Clock.Advance(TimeSpan.FromHours(2));
            var game = IdOf(await _harness.GameAsync(id, 1));

            object[] scores = [Score(1, 0), Score(0, 1), Defeat(teams[0])];
            var codes = await Task.WhenAll(scores.Select(async s => await CodeOf(await _harness.ResultAsync(id, game, s))));

            codes.ShouldBe(["OK", "Championships.ResultConflict", "Championships.ResultConflict"], ignoreOrder: true);
            (await _harness.LogAsync(id)).ShouldEndWith("SlotChanged ResultEntered");
            var winner = codes[0] == "OK" ? 1 : 4;
            TeamsOf(await _harness.GameAsync(id, 4), teams).ShouldBe($"{winner}-?");
        }
    }

    [Fact]
    public async Task The_last_two_scores_at_once_should_finish_the_championship_once()
    {
        var teams = await _harness.TeamsAsync(4);
        for (var round = 0; round < Rounds; round++)
        {
            var id = await _harness.RunningAsync(teams, PlayOff);
            foreach (var (number, loser) in new[] { (1, 3), (2, 2) })
            {
                await JsonOf(await _harness.ResultAsync(id, number, Defeat(teams[loser])));
            }

            var games = await _harness.GamesAsync(id);
            var codes = await Task.WhenAll(
                CodeOfAsync(_harness.ResultAsync(id, IdOf(games[2]), Defeat(teams[3]))), CodeOfAsync(_harness.ResultAsync(id, IdOf(games[3]), Defeat(teams[1]))));

            codes.ShouldBe(["OK", "OK"]);
            (await _harness.StatusAsync(id)).ShouldBe("Finished");
            (await _harness.LogAsync(id)).Split(' ').Count(a => a == "Finished").ShouldBe(1);
        }

        static async Task<string> CodeOfAsync(Task<HttpResponseMessage> response) => await CodeOf(await response);
    }

    [Fact]
    public async Task The_database_should_refuse_what_the_code_would_miss()
    {
        var teams = await _harness.TeamsAsync(3);
        var id = await _harness.RunningAsync(teams, ("system", "League"), ("places", 3));
        await _harness.PlayedAsync(id, 1, 1, 0);
        var games = (await _harness.GamesAsync(id)).Select(IdOf).ToList();

        await ShouldViolateAsync("ex_team_times_no_overlap", $"""
            INSERT INTO championships.team_times (game_id, team_id, is_pending, championship_id, period)
            SELECT '{games[1]}', team_id, true, championship_id, tstzrange(lower(period) + interval '30 minutes', upper(period) + interval '1 hour')
            FROM championships.team_times WHERE game_id = '{games[0]}'
            """);
        await ShouldViolateAsync("ck_winner", $"UPDATE championships.championships SET status = 'Finished' WHERE id = '{id}'");
        await ShouldViolateAsync("ck_winner", $"UPDATE championships.championships SET winner_team_id = '{teams[0].Id}' WHERE id = '{id}'");
        await ShouldViolateAsync("ck_penalties", $"UPDATE championships.games SET result_penalties_a = 1, result_penalties_b = 2 WHERE id = '{games[0]}'");
        await ShouldViolateAsync("ck_result", $"UPDATE championships.games SET result_kind = 'Technical' WHERE id = '{games[0]}'");
        await ShouldViolateAsync("fk_goals_squad_players_application_id_player_id", $"""
            INSERT INTO championships.goals (game_id, player_id, application_id, count)
            SELECT id, '{Guid.NewGuid()}', application_a, 1 FROM championships.games WHERE id = '{games[0]}'
            """);
        await ShouldViolateAsync("ck_game", $"""
            INSERT INTO championships.admin_actions (id, admin_id, action, championship_id, at)
            VALUES ('{Guid.NewGuid()}', '{Guid.NewGuid()}', 'ResultRemoved', '{id}', now())
            """);

        async Task ShouldViolateAsync(string constraint, string sql) =>
            (await Should.ThrowAsync<PostgresException>(() => _harness.ExecuteAsync(sql))).ConstraintName.ShouldBe(constraint);
    }

    private static bool HasSlot(JsonElement game, Guid field) =>
        game.GetProperty("slot") is { ValueKind: JsonValueKind.Object } slot && TextOf(slot, "fieldId") == field.ToString();
}
