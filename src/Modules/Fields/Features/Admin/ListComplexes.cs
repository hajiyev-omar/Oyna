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

/// <summary>GET /admin/complexes: screen A-05.</summary>
internal static class ListComplexes
{
    private const string Active = "Active";
    private const string Hidden = "Hidden";
    private const int MaxSearch = 100;

    internal sealed record Item(
        Guid Id,
        string Name,
        string CompanyName,
        Guid OwnerId,
        string Address,
        int FieldCount,
        string Status,
        DateTimeOffset? HiddenUntil,
        string? HideReason,
        Guid? WaitingChangeId);

    internal sealed record Response(IReadOnlyList<Item> Items, int Page, int PageSize, int Total, int FieldTotal);

    internal sealed record Query(string? Search, string? Status, int Page, int PageSize) : IQuery<Response>;

    internal sealed class Handler(FieldsDbContext db, TimeProvider clock) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (Paging.Check(query.Page, query.PageSize) is { } invalid)
            {
                return invalid;
            }

            var now = clock.GetUtcNow();
            var complexes = db.Complexes.AsNoTracking();
            switch (query.Status)
            {
                case null:
                    break;
                case Active:
                    complexes = complexes.Where(Complex.VisibleAt(now));
                    break;
                case Hidden:
                    complexes = complexes.Where(Complex.HiddenAtTime(now));
                    break;
                default:
                    return Error.Validation("Validation.Status", "The status is Active or Hidden.");
            }

            if (query.Search?.Trim() is { Length: > 0 } search)
            {
                if (search.Length > MaxSearch)
                {
                    return Error.Validation("Validation.Search", $"The search is at most {MaxSearch} characters.");
                }

                var pattern = "%" + search.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
                complexes = complexes.Where(c =>
                    EF.Functions.ILike(c.Name, pattern, "\\") || EF.Functions.ILike(c.CompanyName, pattern, "\\"));
            }

            var total = await complexes.CountAsync(cancellationToken);
            var fieldTotal = await complexes.SelectMany(c => c.Fields).CountAsync(cancellationToken);
            var rows = await complexes
                .OrderBy(c => c.Name).ThenBy(c => c.Id)
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .Select(c => new
                {
                    Complex = c,
                    FieldCount = c.Fields.Count,
                    WaitingChangeId = db.ComplexChanges.Where(x => x.ComplexId == c.Id && x.Status == ChangeStatus.Waiting)
                        .Select(x => (Guid?)x.Id).FirstOrDefault(),
                })
                .ToListAsync(cancellationToken);

            var items = rows.Select(r =>
            {
                var hidden = r.Complex.IsHiddenAt(now);
                return new Item(
                    r.Complex.Id,
                    r.Complex.Name,
                    r.Complex.CompanyName,
                    r.Complex.OwnerId,
                    r.Complex.Address,
                    r.FieldCount,
                    hidden ? Hidden : Active,
                    hidden ? r.Complex.HiddenUntil : null,
                    hidden ? r.Complex.HideReason : null,
                    r.WaitingChangeId);
            }).ToList();
            return new Response(items, query.Page, query.PageSize, total, fieldTotal);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("admin/complexes", async (
                    [Description("Part of the name of the complex or the company")] string? search,
                    [Description("Active or Hidden")] string? status,
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken,
                    int page = 1,
                    int pageSize = Paging.DefaultPageSize) =>
                {
                    var result = await handler.Handle(new Query(search, status, page, pageSize), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdmins()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
