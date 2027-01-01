using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Data;
using Fields.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Fields.Features.Prices;

/// <summary>GET /owner/complexes/{complexId}/prices (O-10): the grids of all fields of a complex, hidden ones too.</summary>
internal static class GetPrices
{
    internal sealed record Query(Guid OwnerId, Guid ComplexId) : IQuery<PricesResponse>;

    internal sealed class Handler(FieldsDbContext db) : IQueryHandler<Query, PricesResponse>
    {
        public async Task<Result<PricesResponse>> Handle(Query query, CancellationToken cancellationToken) =>
            await db.FindOwnAsync(query.ComplexId, query.OwnerId, cancellationToken) is { } complex
                ? PricesResponse.Of(complex)
                : FieldsErrors.ComplexNotFound;
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(PriceRoutes.Prices, async (
                    Guid complexId, IUserContext user, IQueryHandler<Query, PricesResponse> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, complexId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForOwners()
                .Produces<PricesResponse>();
    }
}
