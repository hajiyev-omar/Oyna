using Common.Data;
using Common.Endpoints;
using Common.Messaging;
using Identity.Data;
using Identity.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Identity.Features.Admin;

/// <summary>GET /admin/users/{id}/actions: the log of one user, newest first.</summary>
internal static class ListUserActions
{
    internal sealed record Actor(Guid Id, long Number, string Phone);

    /// <param name="Admin">Null: the platform itself.</param>
    internal sealed record Item(
        Guid Id, string Action, string Reason, Actor? Admin, DateTimeOffset At, string? Role, DateTimeOffset? BlockedUntil);

    internal sealed record Query(Guid UserId, int Page, int PageSize) : IQuery<PagedList<Item>>;

    internal sealed class Handler(IdentityDbContext db) : IQueryHandler<Query, PagedList<Item>>
    {
        public async Task<Result<PagedList<Item>>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (Paging.Check(query.Page, query.PageSize) is { } invalid)
            {
                return invalid;
            }

            if (!await db.Users.AnyAsync(u => u.Id == query.UserId, cancellationToken))
            {
                return IdentityErrors.AccountNotFound;
            }

            var actions = db.AdminActions.AsNoTracking().Where(a => a.UserId == query.UserId);
            var total = await actions.CountAsync(cancellationToken);
            var rows = await actions
                .OrderByDescending(a => a.At).ThenByDescending(a => a.Id)
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .LeftJoin(db.Users, a => a.AdminId, u => u.Id, (action, admin) => new { action, admin })
                .OrderByDescending(r => r.action.At).ThenByDescending(r => r.action.Id)
                .ToListAsync(cancellationToken);

            var items = rows.Select(r => new Item(
                r.action.Id,
                r.action.Action.ToString(),
                r.action.Reason,
                r.admin is null ? null : new Actor(r.admin.Id, r.admin.Number, Phone.MaskForAdmin(r.admin.Phone)),
                r.action.At,
                r.action.Role,
                r.action.BlockedUntil)).ToList();
            return new PagedList<Item>(items, query.Page, query.PageSize, total);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{AdminRoutes.Users}/{{id:guid}}/actions", async (
                    Guid id,
                    IQueryHandler<Query, PagedList<Item>> handler,
                    CancellationToken cancellationToken,
                    int page = 1,
                    int pageSize = Paging.DefaultPageSize) =>
                {
                    var result = await handler.Handle(new Query(id, page, pageSize), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdmins()
                .Produces<PagedList<Item>>()
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
