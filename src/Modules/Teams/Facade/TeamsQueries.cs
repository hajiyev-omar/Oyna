using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Teams.Contracts;
using Teams.Data;
using Teams.Domain;

namespace Teams.Facade;

internal sealed class TeamsQueries(TeamsDbContext db, IOptions<TeamsOptions> options) : ITeamsQueries
{
    public async Task<TeamRoster?> GetRosterAsync(Guid teamId, CancellationToken cancellationToken)
    {
        // A team always has its captain, so no members means no team.
        var members = await db.Members.AsNoTracking()
            .Where(m => m.TeamId == teamId)
            .OrderBy(m => m.JoinedAt).ThenBy(m => m.PlayerId)
            .Select(m => new { m.PlayerId, m.Role })
            .ToListAsync(cancellationToken);
        return members.Count == 0 ? null : new TeamRoster(
            [.. members.Select(m => m.PlayerId)],
            [.. members.Where(m => m.Role != TeamRole.Player).Select(m => m.PlayerId)]);
    }

    public async Task<IReadOnlyDictionary<Guid, TeamCard>> GetCardsAsync(
        IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken) =>
        (await CardsAsync(db.Teams.Where(t => teamIds.Contains(t.Id)), cancellationToken)).ToDictionary(t => t.Id);

    public async Task<IReadOnlyList<TeamCard>> GetTeamsOfCaptainAsync(Guid userId, CancellationToken cancellationToken) =>
        await CardsAsync(
            db.Teams.Where(t => db.Members.Any(m => m.TeamId == t.Id && m.PlayerId == userId && m.Role == TeamRole.Captain)),
            cancellationToken);

    private async Task<List<TeamCard>> CardsAsync(IQueryable<Team> teams, CancellationToken cancellationToken)
    {
        var (newMatches, start) = (options.Value.NewMatches, options.Value.StartRating);

        // One query, so that the captain is always among the players also while the captaincy is handed over.
        var rows = await teams.AsNoTracking()
            .OrderBy(t => t.Name).ThenBy(t => t.Id)
            .Select(t => new
            {
                Team = t,
                Members = db.Members.Where(m => m.TeamId == t.Id).Select(m => new { m.PlayerId, m.Role, m.JoinedAt }).ToList(),
            })
            .AsSingleQuery()
            .ToListAsync(cancellationToken);
        return
        [
            .. rows.Select(r => new TeamCard(
                r.Team.Id,
                r.Team.Name,
                r.Members.Single(m => m.Role == TeamRole.Captain).PlayerId,
                r.Team.VisibleRating(newMatches),
                r.Team.IsNew(newMatches),
                r.Team.VisibleRating(newMatches) ?? start,
                [
                    .. r.Members.OrderBy(m => m.Role == TeamRole.Captain ? 0 : 1).ThenBy(m => m.JoinedAt).ThenBy(m => m.PlayerId)
                        .Select(m => m.PlayerId),
                ])),
        ];
    }
}
