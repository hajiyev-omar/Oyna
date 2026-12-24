using System.ComponentModel;
using Common.Data;
using Common.Endpoints;
using Common.Messaging;
using Companies.Data;
using Companies.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Companies.Features.Admin;

/// <summary>GET /admin/company-applications: the list of A-06, waiting ones first.</summary>
internal static class ListCompanyApplications
{
    private static readonly string[] Statuses =
        [nameof(ApplicationStatus.Submitted), nameof(ApplicationStatus.Approved), nameof(ApplicationStatus.Rejected)];

    internal sealed record Item(
        Guid Id,
        long Number,
        string Status,
        string CompanyName,
        string EmailDomain,
        DateTimeOffset SubmittedAt,
        DateTimeOffset? DecidedAt);

    internal sealed record Response(IReadOnlyList<Item> Items, int Page, int PageSize, int Total, int WaitingTotal);

    internal sealed record Query(string? Status, int Page, int PageSize) : IQuery<Response>;

    internal sealed class Handler(CompaniesDbContext db) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (Paging.Check(query.Page, query.PageSize) is { } invalid)
            {
                return invalid;
            }

            if (query.Status is not null && !Statuses.Contains(query.Status))
            {
                return Error.Validation("Validation.Status", $"The status is one of: {string.Join(", ", Statuses)}.");
            }

            var found = db.Applications.AsNoTracking().Where(a => a.Status != ApplicationStatus.Draft);
            if (query.Status is not null)
            {
                var status = Enum.Parse<ApplicationStatus>(query.Status);
                found = found.Where(a => a.Status == status);
            }

            var total = await found.CountAsync(cancellationToken);
            var waiting = await db.Applications.CountAsync(a => a.Status == ApplicationStatus.Submitted, cancellationToken);

            // An application sent again still has its last decision, so each date sorts only its own group.
            var rows = await found
                .OrderBy(a => a.Status == ApplicationStatus.Submitted ? 0 : 1)
                .ThenBy(a => a.Status == ApplicationStatus.Submitted ? a.SubmittedAt : null)
                .ThenByDescending(a => a.Status == ApplicationStatus.Submitted ? null : a.DecidedAt)
                .ThenBy(a => a.Number)
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .Select(a => new { a.Id, a.Number, a.Status, a.Form, a.SubmittedAt, a.DecidedAt })
                .ToListAsync(cancellationToken);

            // A rejected application may be half-edited by now, so its names can be empty.
            var items = rows.Select(a => new Item(
                a.Id,
                a.Number,
                a.Status.ToString(),
                a.Form.CompanyName ?? string.Empty,
                a.Form.EmailDomain ?? string.Empty,
                a.SubmittedAt!.Value,
                a.DecidedAt)).ToList();
            return new Response(items, query.Page, query.PageSize, total, waiting);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("admin/company-applications", async (
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken,
                    [Description("Submitted, Approved or Rejected; absent for all")] string? status = null,
                    int page = 1,
                    int pageSize = Paging.DefaultPageSize) =>
                {
                    var result = await handler.Handle(new Query(status, page, pageSize), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdmins()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
