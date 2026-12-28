using Championships.Data;
using Championships.Domain;
using Common.Endpoints;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Championships.Features.Admin;

/// <summary>GET /admin/championships/{id}/games. Read again after a 202 to see what became of the new time.</summary>
internal static class ListAdminGames
{
    internal sealed record Response(IReadOnlyList<AdminGameView> Games);

    internal sealed record Query(Guid Id) : IQuery<Response>;

    internal sealed class Handler(ChampionshipsDbContext db, GameViews views) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken) =>
            await db.Championships.AnyAsync(c => c.Id == query.Id, cancellationToken)
                ? new Response(await views.AdminAsync(query.Id, cancellationToken))
                : ChampionshipsErrors.NotFound;
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{ChampionshipRoutes.AdminOne}/games", async (
                    Guid id, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdmins()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
