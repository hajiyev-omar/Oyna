using Championships.Domain;
using Common.Text;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Championships.Data;

/// <summary>
/// The games of the seeded championships, played by the rules of <see cref="Tournament"/>. No events, so the ratings of the teams stay as
/// they were seeded, and no lines in the log: no admin did it.
/// </summary>
internal sealed class GameSeed(ChampionshipsDbContext db, SeedHours hours, Guid adminId, DateTimeOffset now)
{
    private DateOnly Today => BakuTime.DateOf(now);

    public async Task<Tournament> LoadAsync(Championship championship, CancellationToken cancellationToken) => new(
        championship,
        await db.Applications.Include(a => a.Squad)
            .Where(a => a.ChampionshipId == championship.Id && a.Status == ApplicationStatus.Approved).ToListAsync(cancellationToken),
        await db.Games.Include(g => g.Goals).Where(g => g.ChampionshipId == championship.Id).ToListAsync(cancellationToken));

    /// <summary>What <c>POST .../groups</c> does.</summary>
    public Tournament CreateGames(Championship championship, IReadOnlyCollection<Application> approved)
    {
        var games = Tournament.CreateGames(championship, approved).ToList();
        db.Games.AddRange(games);
        return new Tournament(championship, approved, games);
    }

    /// <summary>
    /// The state of the demo: everything in the group of <paramref name="hero"/> is played and its semi-final is tomorrow against "?".
    /// The other group waits for one score of a game that has ended: entering it fills the bracket.
    /// </summary>
    public async Task PlayUntilOneScoreIsMissingAsync(Tournament tournament, Guid hero, CancellationToken cancellationToken)
    {
        var heroGroup = tournament.Games.FirstOrDefault(g => Has(tournament, g, hero))?.GroupNo ?? 1;
        var waiting = tournament.Games.Last(g => g.Stage == Stage.Group && g.GroupNo != heroGroup);
        await PlayGroupsAsync(tournament, waiting, hero, cancellationToken);
        await PlanAsync(tournament, waiting, DaysUntilYesterday(tournament).Reverse(), TeamsOf(tournament, waiting), cancellationToken);
        await PlanSemiFinalsAsync(tournament, hero, cancellationToken);
        KeepTeamTimes(tournament);
    }

    /// <summary>All games of the groups. A game without a free hour stays open.</summary>
    public async Task PlayGroupsAsync(Tournament tournament, CancellationToken cancellationToken)
    {
        await PlayGroupsAsync(tournament, except: null, hero: null, cancellationToken);
        KeepTeamTimes(tournament);
    }

    /// <summary>A league to its winner: one team did not come once, and a game without a free hour is a technical defeat too.</summary>
    public async Task PlayLeagueAsync(Tournament tournament, CancellationToken cancellationToken)
    {
        var missed = tournament.Games[tournament.Games.Count / 2];
        Defeat(tournament, missed);
        await PlayGroupsAsync(tournament, missed, hero: null, cancellationToken);
        foreach (var game in tournament.Games.Where(g => g.Result is null))
        {
            Defeat(tournament, game);
        }

        KeepTeamTimes(tournament);
    }

    /// <summary>
    /// Still waits for that score, so the semi-finals are moved to tomorrow when their day has come. False when somebody has gone on with
    /// this championship: the demo needs another one.
    /// </summary>
    public async Task<bool> RefreshAsync(Tournament tournament, Guid hero, CancellationToken cancellationToken)
    {
        var open = tournament.Games.Where(g => g.Stage == Stage.Group && g.Result is null).ToList();
        if (tournament.Championship.Status != ChampionshipStatus.Running
            || open is not [{ Slot: { } slot, Pending: null }] || slot.EndsAt > now
            || tournament.Games.Any(g => g.Stage != Stage.Group && (g.Result is not null || g.Pending is not null))
            || (tournament.Games.Any(g => Has(tournament, g, hero))
                && !tournament.Games.Any(g => g.Stage == Stage.SemiFinal && Has(tournament, g, hero))))
        {
            return false;
        }

        var tomorrow = Today.AddDays(1);
        var championship = tournament.Championship;
        if (championship.EndsOn < tomorrow.AddDays(1))
        {
            Do(championship.Save(championship.Form with { EndsOn = tomorrow.AddDays(7) }, championship.Version, now));
        }

        var ids = tournament.Games.Where(g => g.Stage == Stage.SemiFinal && !IsOn(g, tomorrow)).Select(g => g.Id).ToList();
        if (ids.Count > 0)
        {
            await db.TeamTimes.Where(t => ids.Contains(t.GameId)).ExecuteDeleteAsync(cancellationToken);
            await PlanSemiFinalsAsync(tournament, hero, cancellationToken);
            db.TeamTimes.AddRange(tournament.Games.Where(g => ids.Contains(g.Id)).SelectMany(g => TeamTime.Of(tournament, g)));
        }

        return true;
    }

    private async Task PlayGroupsAsync(Tournament tournament, Game? except, Guid? hero, CancellationToken cancellationToken)
    {
        var days = DaysUntilYesterday(tournament).ToList();
        var rounds = tournament.Games.Max(g => g.Round) ?? 1;
        foreach (var game in tournament.Games.Where(g => g.Stage == Stage.Group && g != except && g.Result is null))
        {
            // The rounds are spread over the days; when a day is full, the next ones and then the days before.
            var first = (game.Round!.Value - 1) * days.Count / rounds;
            if (await PlanAsync(
                    tournament, game, days.Skip(first).Concat(days.Take(first).Reverse()), TeamsOf(tournament, game), cancellationToken))
            {
                Do(tournament.SetResult(game, ScoreOf(tournament, game, hero), game.ResultNo, adminId, game.Slot!.EndsAt));
            }
        }
    }

    /// <summary>For every team of the championship: nobody knows yet who comes from the other group.</summary>
    private async Task PlanSemiFinalsAsync(Tournament tournament, Guid hero, CancellationToken cancellationToken)
    {
        var tomorrow = Today.AddDays(1);
        Guid[] everybody = [.. tournament.Games.SelectMany(g => TeamsOf(tournament, g)).Distinct()];
        foreach (var game in tournament.Games
                     .Where(g => g.Stage == Stage.SemiFinal && !IsOn(g, tomorrow)).OrderByDescending(g => Has(tournament, g, hero)))
        {
            await PlanAsync(tournament, game, [tomorrow], everybody, cancellationToken);
        }
    }

    private async Task<bool> PlanAsync(
        Tournament tournament, Game game, IEnumerable<DateOnly> days, IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken)
    {
        if (await hours.TakeAsync(days, teamIds, cancellationToken) is not { } slot)
        {
            return false;
        }

        // Planned two days before at the latest, as in life.
        var plannedAt = slot.StartsAt > now ? now : slot.StartsAt.AddDays(-2);
        Do(tournament.Plan(game, slot, adminId, plannedAt));
        tournament.Answer(game, game.RequestNo, problem: null);
        return true;
    }

    /// <summary>The stronger team wins more often, the hero always. The goals are of the players of the squads.</summary>
    private static ResultForm ScoreOf(Tournament tournament, Game game, Guid? hero)
    {
        var (a, b) = (tournament.TeamOf(game.ApplicationA!.Value), tournament.TeamOf(game.ApplicationB!.Value));
        var hasHero = a.TeamId == hero || b.TeamId == hero;
        var (more, less) = (game.Number % 5) switch
        {
            0 => hasHero ? (3, 2) : (2, 2),
            1 => (3, 1),
            2 => (2, 0),
            3 => (4, 2),
            _ => (1, 0),
        };
        var strongerIsA = a.DrawOrder < b.DrawOrder;
        var winnerIsA = hasHero ? a.TeamId == hero : strongerIsA != (game.Number % 7 == 3);
        var (scoreA, scoreB) = winnerIsA ? (more, less) : (less, more);
        return new ResultForm(
            ResultKind.Played, scoreA, scoreB, null, null, [.. GoalsOf(a, scoreA, game.Number), .. GoalsOf(b, scoreB, game.Number)], null);
    }

    private static IEnumerable<(Guid PlayerId, int Count)> GoalsOf(Application team, int score, int number)
    {
        var players = team.Squad.Select(p => p.PlayerId).Order().ToList();
        return Enumerable.Range(0, score).Select(i => players[((number * i * i) + i) % Math.Min(4, players.Count)])
            .GroupBy(p => p).Select(g => (g.Key, g.Count()));
    }

    private void Defeat(Tournament tournament, Game game) => Do(tournament.SetResult(
        game, new ResultForm(ResultKind.Technical, null, null, null, null, [], tournament.TeamIdOf(game.ApplicationB)), game.ResultNo, adminId, now));

    private void KeepTeamTimes(Tournament tournament) =>
        db.TeamTimes.AddRange(tournament.Games.SelectMany(g => TeamTime.Of(tournament, g)));

    private IEnumerable<DateOnly> DaysUntilYesterday(Tournament tournament)
    {
        for (var day = tournament.Championship.StartsOn!.Value; day < Today && day <= tournament.Championship.EndsOn; day = day.AddDays(1))
        {
            yield return day;
        }
    }

    private static bool IsOn(Game game, DateOnly day) => game.Slot is { } slot && BakuTime.DateOf(slot.StartsAt) == day;

    private static bool Has(Tournament tournament, Game game, Guid teamId) => TeamsOf(tournament, game).Contains(teamId);

    private static Guid[] TeamsOf(Tournament tournament, Game game) =>
        [.. new[] { tournament.TeamIdOf(game.ApplicationA), tournament.TeamIdOf(game.ApplicationB) }.OfType<Guid>()];

    private static void Do(Result result)
    {
        if (result.IsFailure)
        {
            throw new InvalidOperationException($"The seed breaks a rule: {result.Error.Code}.");
        }
    }
}
