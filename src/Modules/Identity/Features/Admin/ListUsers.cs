using System.ComponentModel;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Identity.Data;
using Identity.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Identity.Features.Admin;

/// <summary>GET /admin/users: the list of screen A-07, newest first.</summary>
internal static class ListUsers
{
    internal sealed record Item(
        Guid Id,
        long Number,
        string Phone,
        IReadOnlyList<string> Roles,
        string Status,
        DateTimeOffset? BlockedUntil,
        DateTimeOffset CreatedAt);

    internal sealed record Query(string? Search, string? Role, string? Status, int Page, int PageSize) : IQuery<PagedList<Item>>;

    internal sealed class Handler(IdentityDbContext db, TimeProvider clock) : IQueryHandler<Query, PagedList<Item>>
    {
        public async Task<Result<PagedList<Item>>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (AdminPaging.Check(query.Page, query.PageSize) is { } invalid)
            {
                return invalid;
            }

            var now = clock.GetUtcNow();
            var users = db.Users.AsNoTracking();

            if (query.Role is { } role)
            {
                if (!Roles.All.Contains(role))
                {
                    return Error.Validation("Validation.Role", $"The role is one of: {string.Join(", ", Roles.All)}.");
                }

                users = users.Where(u => db.UserRoles.Any(r => r.UserId == u.Id && r.Role == role));
            }

            switch (query.Status)
            {
                case null:
                    break;
                case AdminStatus.Active:
                    users = users.Where(User.NotBlockedAt(now)).Where(u => u.WarnedAt == null);
                    break;
                case AdminStatus.Warned:
                    users = users.Where(User.NotBlockedAt(now)).Where(u => u.WarnedAt != null);
                    break;
                case AdminStatus.Blocked:
                    users = users.Where(User.BlockedAtTime(now));
                    break;
                default:
                    return Error.Validation("Validation.Status", "The status is Active, Warned or Blocked.");
            }

            var search = string.Concat((query.Search ?? string.Empty).Where(c => !char.IsWhiteSpace(c))).TrimStart('+');
            if (search.Length > 0)
            {
                if (!search.All(char.IsAsciiDigit))
                {
                    return InvalidSearch;
                }

                switch (search.Length)
                {
                    case 12 when search.StartsWith("994", StringComparison.Ordinal):
                        users = users.Where(u => u.Phone == "+" + search);
                        break;
                    case 10 when search[0] == '0':
                        users = users.Where(u => u.Phone == "+994" + search.Substring(1));
                        break;
                    case >= 2 and <= 9:
                        users = users.Where(u => u.Phone.EndsWith(search));
                        break;
                    default:
                        return InvalidSearch;
                }
            }

            var total = await users.CountAsync(cancellationToken);
            var rows = await users
                .OrderByDescending(u => u.Number)
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .Select(u => new
                {
                    User = u,
                    Roles = db.UserRoles.Where(r => r.UserId == u.Id).OrderBy(r => r.Role).Select(r => r.Role).ToList(),
                })
                .ToListAsync(cancellationToken);

            var items = rows.Select(r => new Item(
                r.User.Id,
                r.User.Number,
                Phone.MaskForAdmin(r.User.Phone),
                r.Roles,
                AdminStatus.Of(r.User, now),
                r.User.IsBlockedAt(now) ? r.User.BlockedUntil : null,
                r.User.CreatedAt)).ToList();
            return new PagedList<Item>(items, query.Page, query.PageSize, total);
        }

        private static readonly Error InvalidSearch = Error.Validation(
            "Validation.Search", "Search by a full phone or its last 2 to 9 digits.");
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(AdminRoutes.Users, async (
                    [Description("Full phone or its last 2 to 9 digits")] string? search,
                    [Description("Player, Owner, Staff, CompanyHr or Admin")] string? role,
                    [Description("Active, Warned or Blocked")] string? status,
                    IQueryHandler<Query, PagedList<Item>> handler,
                    CancellationToken cancellationToken,
                    int page = 1,
                    int pageSize = PagedList<Item>.DefaultPageSize) =>
                {
                    var result = await handler.Handle(new Query(search, role, status, page, pageSize), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdmins()
                .Produces<PagedList<Item>>();
    }
}

/// <summary>The status admins see: computed from the stored one, the date of the block and the warning.</summary>
internal static class AdminStatus
{
    public const string Active = "Active";
    public const string Warned = "Warned";
    public const string Blocked = "Blocked";

    public static string Of(User user, DateTimeOffset now) =>
        user.IsBlockedAt(now) ? Blocked : user.WarnedAt is not null ? Warned : Active;
}

internal static class AdminPaging
{
    private const int MaxPage = 1_000_000;

    public static Error? Check(int page, int pageSize) =>
        page is < 1 or > MaxPage
            ? Error.Validation("Validation.Page", $"The page is 1 to {MaxPage}.")
            : pageSize is < 1 or > PagedList<object>.MaxPageSize
                ? Error.Validation("Validation.PageSize", $"The page size is 1 to {PagedList<object>.MaxPageSize}.")
                : null;
}
