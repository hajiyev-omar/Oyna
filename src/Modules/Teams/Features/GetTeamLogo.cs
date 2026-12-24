using Common.Endpoints;
using Common.Files;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;
using Teams.Data;
using Teams.Domain;

namespace Teams.Features;

/// <summary>GET /teams/{id}/logo: for every signed-in user, like the page of the team.</summary>
internal static class GetTeamLogo
{
    internal sealed record Response(Stream Content, string ContentType);

    internal sealed record Query(Guid TeamId) : IQuery<Response>;

    internal sealed class Handler(TeamsDbContext db, IFileStorage storage) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var logo = await db.Teams.AsNoTracking()
                .Where(t => t.Id == query.TeamId)
                .Select(t => new { t.LogoKey, t.LogoType })
                .SingleOrDefaultAsync(cancellationToken);

            return logo?.LogoKey is not null && await storage.OpenAsync(logo.LogoKey, cancellationToken) is { } content
                ? new Response(content, logo.LogoType!)
                : TeamsErrors.LogoNotFound;
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{TeamRoutes.One}/logo", async (
                    Guid id,
                    HttpContext http,
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(id), cancellationToken);
                    return result.Match(
                        logo =>
                        {
                            http.Response.Headers.XContentTypeOptions = "nosniff";
                            http.Response.Headers.CacheControl = "private, no-store";
                            return Results.Stream(logo.Content, logo.ContentType);
                        },
                        CustomResults.Problem);
                })
                .ForTeams()
                .Produces(StatusCodes.Status200OK, contentType: FileType.Jpeg, additionalContentTypes: [FileType.Png])
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
