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

/// <summary>GET /admin/championships/{id}/applications: the teams of A-13.</summary>
internal static class ListApplications
{
    internal sealed record Query(Guid ChampionshipId, string? Status, int Page, int PageSize) : IQuery<PagedList<AdminApplication>>;

    internal sealed class Handler(ChampionshipsDbContext db, AdminApplications rows) : IQueryHandler<Query, PagedList<AdminApplication>>
    {
        public async Task<Result<PagedList<AdminApplication>>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (Paging.Check(query.Page, query.PageSize) is { } invalid)
            {
                return invalid;
            }

            var found = db.Applications.AsNoTracking().Where(a => a.ChampionshipId == query.ChampionshipId);
            if (query.Status is not null)
            {
                if (ExactEnum.Parse<ApplicationStatus>(query.Status) is not { } status)
                {
                    return Error.Validation(
                        "Validation.Status", $"The status is one of: {string.Join(", ", Enum.GetNames<ApplicationStatus>())}.");
                }

                found = found.Where(a => a.Status == status);
            }

            if (await db.Championships.AsNoTracking()
                    .SingleOrDefaultAsync(c => c.Id == query.ChampionshipId, cancellationToken) is not { } championship)
            {
                return ChampionshipsErrors.NotFound;
            }

            var page = await found
                .OrderBy(a => a.Status == ApplicationStatus.Approved ? 0 : a.Status == ApplicationStatus.Waiting ? 1 : 2)
                .ThenBy(a => a.Place)
                .ThenBy(a => a.Status == ApplicationStatus.Waiting ? a.AppliedAt : (DateTimeOffset?)null)
                .ThenByDescending(a => a.AppliedAt)
                .ThenBy(a => a.Id)
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .Include(a => a.Squad)
                .ToListAsync(cancellationToken);
            return new PagedList<AdminApplication>(
                await rows.ReadAsync(championship, page, cancellationToken),   // the squads are not written: a line has no such property
                query.Page,
                query.PageSize,
                await found.CountAsync(cancellationToken));
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{ChampionshipRoutes.AdminOne}/applications", async (
                    Guid id,
                    IQueryHandler<Query, PagedList<AdminApplication>> handler,
                    CancellationToken cancellationToken,
                    [Description("Waiting, Approved, Rejected or Withdrawn; absent for all")] string? status = null,
                    int page = 1,
                    int pageSize = Paging.DefaultPageSize) =>
                {
                    var result = await handler.Handle(new Query(id, status, page, pageSize), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdmins()
                .Produces<PagedList<AdminApplication>>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
