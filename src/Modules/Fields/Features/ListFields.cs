using Common.Data;
using Common.Endpoints;
using Common.Messaging;
using Fields.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Fields.Features;

/// <summary>A field of the list: with a location its distance, with a date its hours.</summary>
internal sealed record FoundField : FieldItem
{
    public FoundField(FieldItem field, FieldMatch match)
        : base(field)
    {
        DistanceMeters = match.DistanceMeters is { } distance ? (int)Math.Round(distance) : null;
        Hours = match.Hours;
    }

    public int? DistanceMeters { get; }

    public IReadOnlyList<HourSlot>? Hours { get; }
}

/// <summary>GET /fields: finding a field (M-11, M-13). Offset pages, because M-13 shows the total.</summary>
internal static class ListFields
{
    internal sealed record Query(FieldFilterRequest Filter, int Page, int PageSize) : IQuery<PagedList<FoundField>>;

    internal sealed class Handler(FieldsDbContext db, FieldSearch search, TimeProvider clock)
        : IQueryHandler<Query, PagedList<FoundField>>
    {
        public async Task<Result<PagedList<FoundField>>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (Paging.Check(query.Page, query.PageSize) is { } invalid)
            {
                return invalid;
            }

            var now = clock.GetUtcNow();
            var filter = FieldFilter.Parse(query.Filter, now);
            if (filter.IsFailure)
            {
                return filter.Error;
            }

            var found = await search.FindAsync(filter.Value, now, cancellationToken);
            var page = found.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList();
            var items = await VisibleFields.LoadAsync(db, [.. page.Select(m => m.FieldId)], cancellationToken);
            return new PagedList<FoundField>(
                [.. items.Zip(page, (item, match) => new FoundField(item, match))], query.Page, query.PageSize, found.Count);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("fields", async (
                    [AsParameters] FieldFilterRequest filter,
                    IQueryHandler<Query, PagedList<FoundField>> handler,
                    CancellationToken cancellationToken,
                    int page = 1,
                    int pageSize = Paging.DefaultPageSize) =>
                {
                    var result = await handler.Handle(new Query(filter, page, pageSize), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .WithTags("Fields")
                .AllowAnonymous()
                .Produces<PagedList<FoundField>>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
