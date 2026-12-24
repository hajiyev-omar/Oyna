using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SharedKernel;
using Teams.Data;
using Teams.Domain;

namespace Teams.Features;

/// <summary>GET /teams/mine: the invitations and the teams of M-29.</summary>
internal static class GetMyTeams
{
    private const int MaxInvitations = 50;

    internal sealed record Invitation(
        Guid TeamId, string Name, DateTimeOffset? LogoUpdatedAt, int? Rating, bool IsNew, int MemberCount, DateTimeOffset InvitedAt);

    internal sealed record Item(
        Guid Id,
        string Name,
        string District,
        string Format,
        DateTimeOffset? LogoUpdatedAt,
        int? Rating,
        bool IsNew,
        int? Place,
        int Matches,
        int MemberCount,
        string Role);

    internal sealed record Response(IReadOnlyList<Invitation> Invitations, IReadOnlyList<Item> Teams);

    internal sealed record Query(Guid UserId) : IQuery<Response>;

    internal sealed class Handler(TeamsDbContext db, IOptions<TeamsOptions> options) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var newMatches = options.Value.NewMatches;
            var invitations = await db.OpenJoins.AsNoTracking()
                .Where(j => j.PlayerId == query.UserId && j.Kind == JoinKind.Invitation)
                .OrderByDescending(j => j.CreatedAt).ThenBy(j => j.TeamId)
                .Take(MaxInvitations)
                .Join(db.Teams, j => j.TeamId, t => t.Id, (j, t) => new { j.CreatedAt, Team = t })
                .ToListAsync(cancellationToken);
            var mine = await db.Members.AsNoTracking()
                .Where(m => m.PlayerId == query.UserId)
                .Join(db.Teams, m => m.TeamId, t => t.Id, (m, t) => new { m.Role, m.JoinedAt, Team = t })
                .ToListAsync(cancellationToken);
            var counts = await db.MemberCountsAsync(
                [.. invitations.Select(i => i.Team.Id), .. mine.Select(m => m.Team.Id)], cancellationToken);

            var items = new List<Item>();
            foreach (var row in mine.OrderBy(m => m.Role).ThenBy(m => m.JoinedAt).ThenBy(m => m.Team.Id))
            {
                var team = row.Team;
                items.Add(new Item(
                    team.Id,
                    team.Name,
                    team.District,
                    team.Format,
                    team.LogoUpdatedAt,
                    team.VisibleRating(newMatches),
                    team.IsNew(newMatches),
                    team.IsNew(newMatches) ? null : await db.Teams.PlaceOfAsync(team, newMatches, cancellationToken),
                    team.RatedMatches,
                    counts[team.Id],
                    row.Role.ToString()));
            }

            return new Response(
                [
                    .. invitations.OrderByDescending(i => i.CreatedAt).ThenBy(i => i.Team.Id).Select(i => new Invitation(
                        i.Team.Id,
                        i.Team.Name,
                        i.Team.LogoUpdatedAt,
                        i.Team.VisibleRating(newMatches),
                        i.Team.IsNew(newMatches),
                        counts[i.Team.Id],
                        i.CreatedAt)),
                ],
                items);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{TeamRoutes.Teams}/mine", async (
                    IUserContext user,
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForTeams()
                .Produces<Response>();
    }
}
