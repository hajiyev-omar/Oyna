using Access.Data;
using Access.Domain;
using Common.Identity;
using Common.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Access.Features.Owner;

/// <summary>The body of docs/api/access.yaml <c>StaffMember</c>.</summary>
/// <param name="LastActiveAt">Null: "Gözlənilir".</param>
internal sealed record StaffMemberDto(
    Guid Id,
    string Name,
    string Phone,
    string Role,
    Guid ComplexId,
    string ComplexName,
    DateTimeOffset AddedAt,
    int ScansThisMonth,
    DateTimeOffset? LastActiveAt)
{
    public static async Task<List<StaffMemberDto>> ListAsync(
        AccessDbContext db,
        IQueryable<StaffMember> staff,
        IReadOnlyDictionary<Guid, string> complexNames,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var month = BakuTime.MonthStart(now);
        var rows = await staff.AsNoTracking()
            .OrderByDescending(s => s.AddedAt).ThenBy(s => s.Id)
            .Select(s => new
            {
                Member = s,
                Scans = db.CheckIns.Count(c =>
                    c.StaffId == s.Id && c.Status == CheckInStatus.Confirmed && !c.IsRepeat && c.DecidedAt >= month),
            })
            .ToListAsync(cancellationToken);
        return
        [
            .. rows.Select(r => new StaffMemberDto(
                r.Member.Id, r.Member.Name, r.Member.Phone, r.Member.Role.ToString(), r.Member.ComplexId,
                complexNames[r.Member.ComplexId], r.Member.AddedAt, r.Scans, r.Member.LastActiveAt)),
        ];
    }
}

internal static class OwnerRoutes
{
    public const string Staff = "owner/staff";

    public static RouteHandlerBuilder ForOwners(this RouteHandlerBuilder route) =>
        route
            .WithTags("Staff")
            .RequireAuthorization(Policies.Owner)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
}
