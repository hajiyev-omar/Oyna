using Common.Data;
using Common.Endpoints;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Settings.Data;
using Settings.Domain;
using SharedKernel;

namespace Settings.Features;

/// <summary>GET /admin/settings/history: who changed what and when, newest first.</summary>
internal static class GetSettingsHistory
{
    internal sealed record Item(int Version, DateTimeOffset ChangedAt, Guid ChangedBy, IReadOnlyList<SettingChange> Changes);

    internal sealed record Query(int Page, int PageSize) : IQuery<PagedList<Item>>;

    internal sealed class Handler(SettingsDbContext db) : IQueryHandler<Query, PagedList<Item>>
    {
        public async Task<Result<PagedList<Item>>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (Paging.Check(query.Page, query.PageSize) is { } invalid)
            {
                return invalid;
            }

            // Version 1 is the defaults, not a change.
            var total = await db.Versions.CountAsync(v => v.Version > 1, cancellationToken);

            // One row more than the page: the last item is compared with the version before it.
            var rows = await db.Versions.AsNoTracking()
                .OrderByDescending(v => v.Version)
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize + 1)
                .ToListAsync(cancellationToken);

            var items = rows.Zip(rows.Skip(1), (version, previous) => new Item(
                version.Version, version.ChangedAt, version.ChangedBy!.Value, version.ChangesSince(previous))).ToList();
            return new PagedList<Item>(items, query.Page, query.PageSize, total);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(SettingsRoutes.Settings + "/history", async (
                    IQueryHandler<Query, PagedList<Item>> handler,
                    CancellationToken cancellationToken,
                    int page = 1,
                    int pageSize = Paging.DefaultPageSize) =>
                {
                    var result = await handler.Handle(new Query(page, pageSize), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdmins()
                .Produces<PagedList<Item>>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
