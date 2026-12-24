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

/// <summary>GET /admin/field-applications: screen A-03.</summary>
internal static class ListApplications
{
    private const string New = "New";
    private const string Archive = "Archive";

    internal sealed record Item(
        Guid Id,
        long Number,
        string Status,
        string CompanyName,
        string ComplexName,
        string District,
        int FieldCount,
        int DocumentCount,
        DateTimeOffset SubmittedAt,
        DateTimeOffset? DecidedAt);

    internal sealed record Response(
        IReadOnlyList<Item> Items, int Page, int PageSize, int Total, double? AverageReviewHours);

    internal sealed record Query(string Tab, int Page, int PageSize) : IQuery<Response>;

    internal sealed class Handler(FieldsDbContext db, TimeProvider clock) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (Paging.Check(query.Page, query.PageSize) is { } invalid)
            {
                return invalid;
            }

            var all = db.Applications.AsNoTracking();
            IOrderedQueryable<FieldApplication> tab;
            switch (query.Tab)
            {
                case New:
                    tab = all.Where(a => a.Status == ApplicationStatus.Submitted).OrderBy(a => a.SubmittedAt);
                    break;
                case Archive:
                    tab = all.Where(a => a.Status == ApplicationStatus.Approved || a.Status == ApplicationStatus.Rejected)
                        .OrderByDescending(a => a.DecidedAt);
                    break;
                default:
                    return Error.Validation("Validation.Tab", "The tab is New or Archive.");
            }

            var total = await tab.CountAsync(cancellationToken);
            var rows = await tab.ThenBy(a => a.Number)
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .Select(a => new
                {
                    Application = a,
                    Documents = db.ApplicationFiles.Count(f => f.ApplicationId == a.Id && f.Kind != FileKind.Photo),
                })
                .ToListAsync(cancellationToken);

            var since = clock.GetUtcNow().AddDays(-30);
            var average = await db.Database.SqlQuery<double?>($"""
                    SELECT (extract(epoch FROM avg(decided_at - submitted_at)) / 3600)::float8 AS "Value"
                    FROM fields.applications
                    WHERE status IN ('Approved', 'Rejected') AND decided_at > {since}
                    """)
                .SingleAsync(cancellationToken);

            // A rejected application may be half-edited by now, so its names can be empty.
            var items = rows.Select(r => new Item(
                r.Application.Id,
                r.Application.Number,
                r.Application.Status.ToString(),
                r.Application.Form.CompanyName ?? string.Empty,
                r.Application.Form.ComplexName ?? string.Empty,
                r.Application.Form.District ?? string.Empty,
                r.Application.Form.Fields?.Count ?? 0,
                r.Documents,
                r.Application.SubmittedAt!.Value,
                r.Application.DecidedAt)).ToList();
            return new Response(items, query.Page, query.PageSize, total, average is { } hours ? Math.Round(hours, 1) : null);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("admin/field-applications", async (
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken,
                    [Description("New or Archive")] string tab = New,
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
