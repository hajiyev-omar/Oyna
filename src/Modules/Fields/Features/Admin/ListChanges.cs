using System.ComponentModel;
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

namespace Fields.Features.Admin;

internal static class ChangeRoutes
{
    public const string Changes = "admin/complex-changes";
    public const string One = "admin/complex-changes/{id:guid}";
}

/// <summary>GET /admin/complex-changes: the tab "Dəyişikliklər" of A-03.</summary>
internal static class ListChanges
{
    private const string Waiting = "Waiting";
    private const string Archive = "Archive";

    internal sealed record Item(
        Guid Id,
        Guid ComplexId,
        string ComplexName,
        string CompanyName,
        string District,
        [property: Description("Name, Address, District, Location or Photos")] IReadOnlyList<string> Changed,
        string Status,
        DateTimeOffset SentAt,
        DateTimeOffset? DecidedAt);

    internal sealed record Response(IReadOnlyList<Item> Items, int Page, int PageSize, int Total);

    internal sealed record Query(string Tab, int Page, int PageSize) : IQuery<Response>;

    internal sealed class Handler(FieldsDbContext db) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (Paging.Check(query.Page, query.PageSize) is { } invalid)
            {
                return invalid;
            }

            var all = db.ComplexChanges.AsNoTracking();
            IOrderedQueryable<ComplexChange> tab;
            switch (query.Tab)
            {
                case Waiting:
                    tab = all.Where(c => c.Status == ChangeStatus.Waiting).OrderBy(c => c.SentAt).ThenBy(c => c.Number);
                    break;
                case Archive:
                    tab = all.Where(c => c.Status == ChangeStatus.Approved || c.Status == ChangeStatus.Rejected)
                        .OrderByDescending(c => c.ClosedAt).ThenByDescending(c => c.Number);
                    break;
                default:
                    return Error.Validation("Validation.Tab", "The tab is Waiting or Archive.");
            }

            var total = await tab.CountAsync(cancellationToken);
            var changes = await tab.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(cancellationToken);
            var ids = changes.Select(c => c.ComplexId).ToList();
            var companies = await db.Complexes.Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.CompanyName, cancellationToken);
            return new Response(
                [
                    .. changes.Select(c => new Item(
                        c.Id, c.ComplexId, c.Old.Name, companies[c.ComplexId], c.Old.District, [.. c.Changed.Select(p => p.ToString())],
                        c.Status.ToString(), c.SentAt, c.ClosedAt)),
                ],
                query.Page, query.PageSize, total);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(ChangeRoutes.Changes, async (
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken,
                    [Description("Waiting or Archive")] string tab = Waiting,
                    int page = 1,
                    int pageSize = Paging.DefaultPageSize) =>
                {
                    var result = await handler.Handle(new Query(tab, page, pageSize), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdmins()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
