using Microsoft.EntityFrameworkCore;
using Teams.Contracts;
using Teams.Data;
using Teams.Domain;

namespace Teams.Facade;

internal sealed class TeamsQueries(TeamsDbContext db) : ITeamsQueries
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
}
