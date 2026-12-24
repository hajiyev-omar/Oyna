using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Players.Contracts;
using SharedKernel;
using Teams.Data;
using Teams.Domain;

namespace Teams.Features;

/// <summary>GET /teams/{id}: M-31 and the roster of M-32.</summary>
internal static class GetTeam
{
    internal sealed record Query(Guid UserId, Guid TeamId) : IQuery<TeamView>;

    internal sealed class Handler(TeamsDbContext db, IPlayersQueries players, IOptions<TeamsOptions> options)
        : IQueryHandler<Query, TeamView>
    {
        public async Task<Result<TeamView>> Handle(Query query, CancellationToken cancellationToken) =>
            await TeamView.LoadAsync(
                db, players, query.TeamId, query.UserId, options.Value.NewMatches, cancellationToken) is { } team
                ? team
                : TeamsErrors.TeamNotFound;
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(TeamRoutes.One, async (
                    Guid id,
                    IUserContext user,
                    IQueryHandler<Query, TeamView> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForTeams()
                .Produces<TeamView>()
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
