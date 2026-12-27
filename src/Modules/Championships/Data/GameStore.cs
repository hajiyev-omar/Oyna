using Championships.Contracts;
using Championships.Domain;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using SharedKernel;
using Wolverine.EntityFrameworkCore;

namespace Championships.Data;

/// <summary>
/// Every change of a game: under the lock of its championship, by the rules of <see cref="Tournament"/>. Compares the games before and
/// after, tells Bookings about the hours and Teams about the results, and writes the lines of the log, all in one transaction.
/// </summary>
internal sealed class GameStore(
    ChampionshipsDbContext db, ChampionshipStore store, IDbContextOutbox<ChampionshipsDbContext> outbox)
{
    public Task<Result> ChangeAsync(
        Guid championshipId, Func<Tournament, DateTimeOffset, Result> change, CancellationToken cancellationToken) =>
        store.ChangeAsync(championshipId, async (championship, now) =>
        {
            var tournament = new Tournament(
                championship,
                await db.Applications.Include(a => a.Squad)
                    .Where(a => a.ChampionshipId == championshipId && a.Status == ApplicationStatus.Approved)
                    .ToListAsync(cancellationToken),
                await db.Games.Include(g => g.Goals).Where(g => g.ChampionshipId == championshipId).ToListAsync(cancellationToken));
            var before = tournament.Games.ToDictionary(g => g.Id, g => new State(g.RequestNo, g.ResultNo, TimesOf(tournament, g)));

            var result = change(tournament, now);
            if (result.IsSuccess)
            {
                result = await KeepTeamTimesAsync(tournament, before, cancellationToken);
            }

            if (result.IsFailure)
            {
                return result;
            }

            foreach (var line in tournament.Log)
            {
                store.Log(line.AdminId, line.Action, championshipId, now, details: line.Details, gameId: line.GameId);
            }

            foreach (var game in tournament.Games)
            {
                await PublishAsync(tournament, game, before[game.Id], now);
            }

            return result;
        }, cancellationToken);

    /// <summary>Does nothing when there is no such game.</summary>
    public async Task<Result> ChangeGameAsync(
        Guid gameId, Func<Tournament, Game, DateTimeOffset, Result> change, CancellationToken cancellationToken)
    {
        var championshipId = await db.Games.Where(g => g.Id == gameId)
            .Select(g => (Guid?)g.ChampionshipId).SingleOrDefaultAsync(cancellationToken);
        return championshipId is { } id
            ? await ChangeAsync(id, (tournament, now) => change(tournament, tournament.Find(gameId)!, now), cancellationToken)
            : Result.Success();
    }

    private sealed record State(long RequestNo, int ResultNo, HashSet<(Guid TeamId, bool IsPending, GameSlot Slot)> Times);

    private static HashSet<(Guid TeamId, bool IsPending, GameSlot Slot)> TimesOf(Tournament tournament, Game game) =>
    [
        .. from team in new[] { tournament.TeamIdOf(game.ApplicationA), tournament.TeamIdOf(game.ApplicationB) }
           where team is not null
           from time in new[] { (IsPending: false, game.Slot), (IsPending: true, Slot: game.Pending) }
           where time.Slot is not null
           select (team.Value, time.IsPending, time.Slot),
    ];

    /// <summary>
    /// The same rule inside one championship is in <see cref="Tournament"/>; here are the others. The locks of the teams, by id, make
    /// two championships wait for each other. A new time is refused; a game that has just got a busy team loses its time instead,
    /// because the score that sent the team there is right.
    /// </summary>
    private async Task<Result> KeepTeamTimesAsync(
        Tournament tournament, Dictionary<Guid, State> before, CancellationToken cancellationToken)
    {
        var changed = tournament.Games.Where(g => !TimesOf(tournament, g).SetEquals(before[g.Id].Times)).ToList();
        if (changed.Count == 0)
        {
            return Result.Success();
        }

        foreach (var team in changed.SelectMany(g => TimesOf(tournament, g)).Select(t => t.TeamId).Distinct().Order())
        {
            await db.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtext({"team:" + team}))", cancellationToken);
        }

        foreach (var game in changed)
        {
            var busy = new HashSet<Guid>();
            foreach (var (team, _, slot) in TimesOf(tournament, game).Except(before[game.Id].Times))
            {
                var period = PeriodOf(slot);
                if (await db.TeamTimes.AnyAsync(
                        t => t.TeamId == team && t.ChampionshipId != tournament.Championship.Id && t.Period.Overlaps(period), cancellationToken))
                {
                    busy.Add(team);
                }
            }

            if (busy.Count == 0)
            {
                continue;
            }

            if (game.Pending is not null && game.RequestNo != before[game.Id].RequestNo)
            {
                return ChampionshipsErrors.TeamBusy([.. busy.Order()]);
            }

            tournament.ClearTime(game, tournament.Log[0].AdminId, SlotProblem.TeamBusy);
        }

        // Before the new rows are inserted: two games can exchange their teams at one hour.
        var ids = changed.Select(g => g.Id).ToList();
        await db.TeamTimes.Where(t => ids.Contains(t.GameId)).ExecuteDeleteAsync(cancellationToken);
        db.TeamTimes.AddRange(changed.SelectMany(g => TimesOf(tournament, g).Select(t => new TeamTime
        {
            GameId = g.Id,
            TeamId = t.TeamId,
            IsPending = t.IsPending,
            ChampionshipId = tournament.Championship.Id,
            Period = PeriodOf(t.Slot),
        })));
        return Result.Success();
    }

    private async Task PublishAsync(Tournament tournament, Game game, State before, DateTimeOffset now)
    {
        if (game.RequestNo != before.RequestNo)
        {
            if (game.Pending is { } slot)
            {
                await outbox.PublishAsync(new GameSlotRequestedV1(
                    Guid.NewGuid(), now, game.RequestNo, game.Id, slot.FieldId, slot.StartsAt, slot.EndsAt));
            }
            else
            {
                await outbox.PublishAsync(new GameSlotReleasedV1(Guid.NewGuid(), now, game.RequestNo, game.Id));
            }
        }

        if (game.ResultNo != before.ResultNo)
        {
            var played = game.Result is { Kind: ResultKind.Played } result ? result : null;
            await outbox.PublishAsync(new GameResultChangedV1(
                Guid.NewGuid(), now, game.ResultNo, game.Id, tournament.TeamIdOf(game.ApplicationA)!.Value,
                tournament.TeamIdOf(game.ApplicationB)!.Value, played?.ScoreA, played?.ScoreB));
        }
    }

    private static NpgsqlRange<DateTime> PeriodOf(GameSlot slot) => new(slot.StartsAt.UtcDateTime, true, slot.EndsAt.UtcDateTime, false);
}
