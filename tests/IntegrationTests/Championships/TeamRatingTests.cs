using Championships.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Wolverine;
using static IntegrationTests.Championships.ChampionshipHarness;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Championships;

/// <summary>What the games of a championship do to the ratings of the teams, from the event to the log. The numbers are in Teams.UnitTests.</summary>
[Collection(PostgresCollection.Name)]
public sealed class TeamRatingTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly ChampionshipHarness _harness = new(postgres);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    [Fact]
    public async Task A_score_its_correction_and_its_removal_should_reach_the_teams()
    {
        TestTeam[] teams = [await _harness.TeamAsync(rating: 1700), await _harness.TeamAsync(rating: 1500), await _harness.TeamAsync(rating: 1400)];
        var id = await _harness.RunningAsync(teams, ("system", "League"), ("places", 3));
        var players = await PlayersAsync();
        await _harness.PlayedAsync(id, 1, 1, 0);   // 1500 beats 1400
        await RatingsShouldBeAsync(teams, "1700 1509 1391", "5 6 6");

        var game = IdOf(await _harness.GameAsync(id, 1));
        await JsonOf(await _harness.ResultAsync(id, game, Score(1, 1, 1)));
        await RatingsShouldBeAsync(teams, "1700 1497 1403", "5 6 6");
        await JsonOf(await _harness.ResultAsync(id, game, Defeat(teams[1], 2)));
        await RatingsShouldBeAsync(teams, "1700 1500 1400", "5 5 5");
        await JsonOf(await _harness.ResultAsync(id, game, Score(1, 0, 3)));
        await RatingsShouldBeAsync(teams, "1700 1509 1391", "5 6 6");
        await JsonOf(await _harness.RemoveResultAsync(id, game, 4));
        await RatingsShouldBeAsync(teams, "1700 1500 1400", "5 5 5");

        (await PlayersAsync()).ShouldBe(players);
        (await JsonOf(await teams[1].Captain.GetAsync($"/api/v1/teams/{teams[1].Id}"))).GetProperty("record").GetProperty("matches").GetInt32().ShouldBe(0);

        Task<string> PlayersAsync() => _harness.ScalarAsync<string>("SELECT count(*) || ' ' || sum(rating) || ' ' || (SELECT count(*) FROM players.rating_changes) FROM players.players");
    }

    [Fact]
    public async Task The_record_should_show_a_corrected_game_once_and_in_its_place()
    {
        TestTeam[] teams = [await _harness.TeamAsync(rating: 1700), await _harness.TeamAsync(rating: 1500)];
        Guid[] games = [Guid.NewGuid(), Guid.NewGuid()];
        await SendAsync(games[0], 1, teams, 2, 0);
        _harness.Clock.Advance(TimeSpan.FromMinutes(5));
        await SendAsync(games[1], 1, teams, 1, 1);
        _harness.Clock.Advance(TimeSpan.FromMinutes(5));
        await SendAsync(games[0], 2, teams, 0, 2);

        (await JsonOf(await teams[0].Captain.GetAsync($"/api/v1/teams/{teams[0].Id}"))).GetProperty("record").GetRawText()
            .ShouldBe("""{"matches":2,"wins":0,"draws":1,"losses":1,"last":["Draw","Loss"]}""");
    }

    [Fact]
    public async Task Events_at_once_twice_and_in_any_order_should_count_once()
    {
        for (var round = 0; round < 10; round++)
        {
            TestTeam[] teams = [await _harness.TeamAsync(rating: 1700), await _harness.TeamAsync(rating: 1500)];
            var (first, second) = (Guid.NewGuid(), Guid.NewGuid());

            // Two games of the same teams, named the other way round: the locks must not block each other.
            await Task.WhenAll(
                SendAsync(first, 2, teams, null, null), SendAsync(first, 1, teams, 3, 0), SendAsync(first, 1, teams, 3, 0),
                SendAsync(first, 2, teams, null, null), SendAsync(second, 1, [teams[1], teams[0]], 1, 1),
                SendAsync(second, 1, [teams[1], teams[0]], 1, 1));

            (await _harness.ScalarAsync<string>($"""
                SELECT string_agg(rated_matches || ' ' || (rating = (SELECT sum(delta) FROM teams.rating_changes c WHERE c.team_id = t.id)
                    + CASE WHEN t.id = '{teams[0].Id}' THEN 1700 ELSE 1500 END), ' ') FROM teams.teams t
                WHERE id IN ('{teams[0].Id}', '{teams[1].Id}')
                """)).ShouldBe("6 true 6 true");
            (await _harness.ScalarAsync<long>(
                    $"SELECT sum(delta)::bigint FROM teams.rating_changes WHERE match_id = '{first}' AND team_id = '{teams[0].Id}'")).ShouldBe(0);
        }
    }

    private Task SendAsync(Guid game, int number, TestTeam[] teams, int? a, int? b) =>
        _harness.Api.Services.GetRequiredService<IMessageBus>().InvokeAsync(
            new GameResultChangedV1(Guid.NewGuid(), _harness.Clock.GetUtcNow(), number, game, teams[0].Id, teams[1].Id, a, b));

    private async Task RatingsShouldBeAsync(IReadOnlyList<TestTeam> teams, string ratings, string matches)
    {
        var sql = $"""
            SELECT string_agg(rating::text, ' ' ORDER BY n) || ' / ' || string_agg(rated_matches::text, ' ' ORDER BY n)
            FROM unnest(ARRAY[{string.Join(", ", teams.Select(t => $"'{t.Id}'::uuid"))}]) WITH ORDINALITY AS x(id, n) JOIN teams.teams t USING (id)
            """;
        for (var i = 0; i < 400 && await _harness.ScalarAsync<string>(sql) != $"{ratings} / {matches}"; i++)
        {
            await Task.Delay(25);
        }

        (await _harness.ScalarAsync<string>(sql)).ShouldBe($"{ratings} / {matches}");
    }
}
