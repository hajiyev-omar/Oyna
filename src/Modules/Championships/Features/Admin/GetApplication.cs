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

/// <summary>GET /admin/championships/{id}/applications/{applicationId}: with the squad.</summary>
internal static class GetApplication
{
    internal sealed record Query(Guid ChampionshipId, Guid ApplicationId) : IQuery<AdminApplicationWithSquad>;

    internal sealed class Handler(ChampionshipsDbContext db, AdminApplications rows) : IQueryHandler<Query, AdminApplicationWithSquad>
    {
        public async Task<Result<AdminApplicationWithSquad>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (await db.FindApplicationAsync(query.ChampionshipId, query.ApplicationId, cancellationToken) is not { } application)
            {
                return ChampionshipsErrors.ApplicationNotFound;
            }

            var championship = await db.Championships.AsNoTracking().SingleAsync(c => c.Id == query.ChampionshipId, cancellationToken);
            return (await rows.ReadAsync(championship, [application], cancellationToken))[0];
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(ChampionshipRoutes.AdminApplication, async (
                    Guid id,
                    Guid applicationId,
                    IQueryHandler<Query, AdminApplicationWithSquad> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(id, applicationId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdmins()
                .Produces<AdminApplicationWithSquad>()
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
