using Championships.Data;
using Championships.Domain;
using Microsoft.EntityFrameworkCore;
using Teams.Contracts;

namespace Championships.Features.Applications;

/// <summary>Who takes part in some championships already, as far as it matters to some teams.</summary>
internal sealed class Entries(
    IReadOnlyDictionary<Guid, int> approved, IReadOnlyList<(Guid ChampionshipId, Guid TeamId, Guid PlayerId)> squads)
{
    private int ApprovedIn(Guid championshipId) => approved.GetValueOrDefault(championshipId);

    /// <summary>Waiting or approved.</summary>
    private bool HasApplied(Guid championshipId, TeamCard team) =>
        squads.Any(s => s.ChampionshipId == championshipId && s.TeamId == team.Id);

    /// <summary>Players of this team who are in a waiting or approved squad of another one.</summary>
    public IReadOnlySet<Guid> TakenFrom(Guid championshipId, TeamCard team) =>
        squads.Where(s => s.ChampionshipId == championshipId && s.TeamId != team.Id && team.Players.Contains(s.PlayerId))
            .Select(s => s.PlayerId).ToHashSet();

    /// <summary>What M-43 shows and what applying asks.</summary>
    public (IReadOnlyList<Requirement> Requirements, ApplyObstacle? Obstacle) Check(
        Championship championship, TeamCard team, DateTimeOffset now)
    {
        var requirements = Suitability.Of(championship, team, TakenFrom(championship.Id, team));
        return (requirements,
            Suitability.ObstacleOf(championship, ApprovedIn(championship.Id), HasApplied(championship.Id, team), requirements, now));
    }
}

internal static class EntriesQueries
{
    public static async Task<Entries> EntriesAsync(
        this ChampionshipsDbContext db,
        IReadOnlyCollection<Guid> championshipIds,
        IReadOnlyCollection<TeamCard> teams,
        CancellationToken cancellationToken)
    {
        var teamIds = teams.Select(t => t.Id).ToList();
        var players = teams.SelectMany(t => t.Players).Distinct().ToList();
        var squads = await db.SquadPlayers
            .Where(p => championshipIds.Contains(p.ChampionshipId) && !p.IsReleased)
            .Join(db.Applications, p => p.ApplicationId, a => a.Id, (p, a) => new { p.ChampionshipId, a.TeamId, p.PlayerId })
            .Where(p => teamIds.Contains(p.TeamId) || players.Contains(p.PlayerId))
            .ToListAsync(cancellationToken);
        return new Entries(
            await db.ApprovedAsync(championshipIds, cancellationToken),
            [.. squads.Select(s => (s.ChampionshipId, s.TeamId, s.PlayerId))]);
    }
}
