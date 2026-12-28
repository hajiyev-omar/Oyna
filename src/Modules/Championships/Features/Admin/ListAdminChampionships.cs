using System.ComponentModel;
using Championships.Data;
using Championships.Domain;
using Common.Data;
using Common.Endpoints;
using Common.Messaging;
using Common.Validation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Championships.Features.Admin;

/// <summary>GET /admin/championships: screen A-11.</summary>
internal static class ListAdminChampionships
{
    internal sealed record Item(
        Guid Id,
        NameView Name,
        string Status,
        string? Format,
        string? System,
        bool CorporateOnly,
        DateOnly? StartsOn,
        DateOnly? EndsOn,
        int Teams,
        int? Places,
        int Waiting,
        long? EntryFeeMinor);

    internal sealed record Query(string? Status, int Page, int PageSize) : IQuery<PagedList<Item>>;

    internal sealed class Handler(ChampionshipsDbContext db) : IQueryHandler<Query, PagedList<Item>>
    {
        public async Task<Result<PagedList<Item>>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (Paging.Check(query.Page, query.PageSize) is { } invalid)
            {
                return invalid;
            }

            var found = db.Championships.AsNoTracking();
            if (query.Status is not null)
            {
                if (ExactEnum.Parse<ChampionshipStatus>(query.Status) is not { } status)
                {
                    return Error.Validation(
                        "Validation.Status", $"The status is one of: {string.Join(", ", Enum.GetNames<ChampionshipStatus>())}.");
                }

                found = found.Where(c => c.Status == status);
            }

            var rows = await found
                .OrderBy(c => c.Status == ChampionshipStatus.Registration ? 0
                    : c.Status == ChampionshipStatus.Closed ? 1
                    : c.Status == ChampionshipStatus.Running ? 2
                    : c.Status == ChampionshipStatus.Draft ? 3
                    : c.Status == ChampionshipStatus.Finished ? 4 : 5)
                .ThenBy(c => c.StartsOn).ThenBy(c => c.CreatedAt).ThenBy(c => c.Id)
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .Select(c => new
                {
                    Championship = c,
                    Teams = db.Applications.Count(a => a.ChampionshipId == c.Id && a.Status == ApplicationStatus.Approved),
                    Waiting = db.Applications.Count(a => a.ChampionshipId == c.Id && a.Status == ApplicationStatus.Waiting),
                })
                .ToListAsync(cancellationToken);
            return new PagedList<Item>(
                [.. rows.Select(r => Of(r.Championship, r.Teams, r.Waiting))],
                query.Page,
                query.PageSize,
                await found.CountAsync(cancellationToken));
        }

        private static Item Of(Championship c, int teams, int waiting) => new(
            c.Id, new NameView(c.NameAz, c.NameRu, c.NameEn), c.Status.ToString(), c.Format, c.PlaySystem?.ToString(), c.CorporateOnly,
            c.StartsOn, c.EndsOn, teams, c.Places, waiting, c.EntryFeeMinor);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(ChampionshipRoutes.Admin, async (
                    IQueryHandler<Query, PagedList<Item>> handler,
                    CancellationToken cancellationToken,
                    [Description("Draft, Registration, Closed, Running, Finished or Cancelled; absent for all")] string? status = null,
                    int page = 1,
                    int pageSize = Paging.DefaultPageSize) =>
                {
                    var result = await handler.Handle(new Query(status, page, pageSize), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdmins()
                .Produces<PagedList<Item>>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
