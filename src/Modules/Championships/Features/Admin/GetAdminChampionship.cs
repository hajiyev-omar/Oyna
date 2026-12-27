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

/// <summary>GET /admin/championships/{id}: A-12 and the head and the groups of A-13.</summary>
internal static class GetAdminChampionship
{
    internal sealed record Query(Guid Id) : IQuery<AdminChampionship>;

    internal sealed class Handler(ChampionshipsDbContext db, ChampionshipViews views) : IQueryHandler<Query, AdminChampionship>
    {
        public async Task<Result<AdminChampionship>> Handle(Query query, CancellationToken cancellationToken) =>
            await db.Championships.AnyAsync(c => c.Id == query.Id, cancellationToken)
                ? await views.AdminAsync(query.Id, cancellationToken)
                : ChampionshipsErrors.NotFound;
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(ChampionshipRoutes.AdminOne, async (
                    Guid id, IQueryHandler<Query, AdminChampionship> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdmins()
                .Produces<AdminChampionship>()
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
