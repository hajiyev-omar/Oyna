using Common.Endpoints;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Fields.Features;

/// <summary>GET /fields/map: one point per complex with the fields found there (M-12).</summary>
internal static class GetFieldMap
{
    internal sealed record Point(
        Guid ComplexId,
        string Name,
        double Latitude,
        double Longitude,
        int? DistanceMeters,
        long PriceFromMinor,
        IReadOnlyList<Guid> FieldIds);

    internal sealed record Response(IReadOnlyList<Point> Points);

    internal sealed record Query(FieldFilterRequest Filter) : IQuery<Response>;

    internal sealed class Handler(FieldSearch search, TimeProvider clock) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            var filter = FieldFilter.Parse(query.Filter, now);
            if (filter.IsFailure)
            {
                return filter.Error;
            }

            var found = await search.FindAsync(filter.Value, now, cancellationToken);
            var points = found
                .GroupBy(m => m.ComplexId)   // keeps the order of the list
                .Select(g => (First: g.First(), Fields: g))
                .Select(g => new Point(
                    g.First.ComplexId,
                    g.First.ComplexName,
                    g.First.Latitude,
                    g.First.Longitude,
                    g.First.DistanceMeters is { } distance ? (int)Math.Round(distance) : null,
                    g.Fields.Min(m => m.LowestPriceMinor),
                    [.. g.Fields.Select(m => m.FieldId)]));
            return new Response([.. points]);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("fields/map", async (
                    [AsParameters] FieldFilterRequest filter,
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(filter), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .WithTags("Fields")
                .AllowAnonymous()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
