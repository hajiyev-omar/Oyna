using Common.Data;
using Common.Endpoints;
using Common.Messaging;
using Fields.Data;
using Fields.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Fields.Features;

/// <summary>GET /fields: fields of visible complexes. A short list for the MVP; search and distance come later.</summary>
internal static class ListFields
{
    internal sealed record Query(int Page, int PageSize) : IQuery<PagedList<FieldItem>>;

    internal sealed class Handler(FieldsDbContext db, TimeProvider clock) : IQueryHandler<Query, PagedList<FieldItem>>
    {
        public async Task<Result<PagedList<FieldItem>>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (Paging.Check(query.Page, query.PageSize) is { } invalid)
            {
                return invalid;
            }

            var visible =
                from complex in db.Complexes.AsNoTracking().Where(Complex.VisibleAt(clock.GetUtcNow()))
                from field in complex.Fields
                select new { complex.Name, complex.Id, field.Position, FieldId = field.Id };
            var total = await visible.CountAsync(cancellationToken);
            var ids = await visible
                .OrderBy(r => r.Name).ThenBy(r => r.Id).ThenBy(r => r.Position)
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .Select(r => r.FieldId)
                .ToListAsync(cancellationToken);

            var items = await VisibleFields.LoadAsync(db, ids, cancellationToken);
            return new PagedList<FieldItem>(items, query.Page, query.PageSize, total);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("fields", async (
                    IQueryHandler<Query, PagedList<FieldItem>> handler,
                    CancellationToken cancellationToken,
                    int page = 1,
                    int pageSize = Paging.DefaultPageSize) =>
                {
                    var result = await handler.Handle(new Query(page, pageSize), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .WithTags("Fields")
                .AllowAnonymous()
                .Produces<PagedList<FieldItem>>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
