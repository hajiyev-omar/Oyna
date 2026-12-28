using Common.Endpoints;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Settings.Data;
using SharedKernel;

namespace Settings.Features;

/// <summary>GET /admin/settings: the values of A-16 and the version to send back when saving.</summary>
internal static class GetSettings
{
    internal sealed record Query : IQuery<SettingsResponse>;

    internal sealed class Handler(SettingsDbContext db) : IQueryHandler<Query, SettingsResponse>
    {
        public async Task<Result<SettingsResponse>> Handle(Query query, CancellationToken cancellationToken) =>
            SettingsResponse.From(await db.CurrentAsync(cancellationToken));
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(SettingsRoutes.Settings, async (
                    IQueryHandler<Query, SettingsResponse> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdmins()
                .Produces<SettingsResponse>();
    }
}
