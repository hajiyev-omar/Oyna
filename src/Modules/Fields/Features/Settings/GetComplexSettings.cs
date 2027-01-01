using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Fields.Features.Settings;

/// <summary>GET /owner/complexes/{complexId}/settings: the form of O-08.</summary>
internal static class GetComplexSettings
{
    internal sealed record Query(Guid OwnerId, Guid ComplexId) : IQuery<ComplexSettingsResponse>;

    internal sealed class Handler(SettingsView view) : IQueryHandler<Query, ComplexSettingsResponse>
    {
        public async Task<Result<ComplexSettingsResponse>> Handle(Query query, CancellationToken cancellationToken) =>
            await view.LoadAsync(query.ComplexId, query.OwnerId, cancellationToken) is { } settings
                ? settings
                : FieldsErrors.ComplexNotFound;
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(SettingsRoutes.Settings, async (
                    Guid complexId, IUserContext user, IQueryHandler<Query, ComplexSettingsResponse> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, complexId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForOwnerSettings()
                .Produces<ComplexSettingsResponse>();
    }
}
