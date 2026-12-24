using Common.Identity;
using FluentValidation;
using Identity.Data;
using Identity.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Identity.Features.Admin;

internal sealed record ReasonRequest(string Reason);

/// <summary>What to write to the log. <see cref="Nothing"/>: the state was already as asked, nothing to save.</summary>
internal sealed record AdminEntry(AdminActionType Action, string? Role = null, DateTimeOffset? BlockedUntil = null)
{
    public static readonly AdminEntry Nothing = new(default(AdminActionType));
}

/// <summary>
/// Runs one admin action on a user: the change and its log line in one transaction. Actions run one at a time under an
/// advisory lock, and the caller's role is read again under it, so two admins cannot remove each other in parallel.
/// </summary>
internal sealed class AdminActions(IdentityDbContext db, IUserContext caller, TimeProvider clock)
{
    public Guid AdminId => caller.UserId;

    public async Task<Result> RunAsync(
        Guid userId,
        string reason,
        Func<User, DateTimeOffset, Task<Result<AdminEntry>>> change,
        CancellationToken cancellationToken,
        string? newPhone = null)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtext('identity:admin'))", cancellationToken);
        var now = clock.GetUtcNow();

        if (!await ActiveAdmins(now).AnyAsync(u => u.Id == AdminId, cancellationToken))
        {
            return IdentityErrors.NotAdmin;
        }

        var phone = await db.Users.Where(u => u.Id == userId).Select(u => u.Phone).SingleOrDefaultAsync(cancellationToken);
        if (phone is null)
        {
            return IdentityErrors.AccountNotFound;
        }

        // Numbers before the user row, as in VerifyCode; sorted, so two calls cannot wait for each other. Only admin
        // actions change a phone, so it is still the one read above.
        string[] numbers = newPhone is null || newPhone == phone ? [phone] : [phone, newPhone];
        foreach (var number in numbers.Order(StringComparer.Ordinal))
        {
            await OtpLedger.LockAsync(db, number, cancellationToken);
        }

        var user = (await UserLock.ByIdAsync(db, userId, cancellationToken))!;
        var result = await change(user, now);
        if (result.IsFailure)
        {
            return result.Error;
        }

        var entry = result.Value;
        if (ReferenceEquals(entry, AdminEntry.Nothing))
        {
            return Result.Success();
        }

        db.AdminActions.Add(new AdminAction
        {
            Id = Guid.NewGuid(),
            AdminId = AdminId,
            UserId = userId,
            Action = entry.Action,
            Reason = reason,
            At = now,
            Role = entry.Role,
            BlockedUntil = entry.BlockedUntil,
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result.Success();
    }

    public IQueryable<User> ActiveAdmins(DateTimeOffset now) =>
        db.Users.AsNoTracking()
            .Where(User.NotBlockedAt(now))
            .Where(u => db.UserRoles.Any(r => r.UserId == u.Id && r.Role == Roles.Admin));

    /// <summary>Ends the refresh tokens. The access tokens end with <see cref="User.SessionVersion"/>.</summary>
    public Task RevokeSessionsAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);

    public Task CloseCodesAsync(string phone, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.OtpCodes
            .Where(c => c.Phone == phone && c.ClosedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.ClosedAt, now), cancellationToken);
}

internal static class AdminRules
{
    public const int MinReason = 3;
    public const int MaxReason = 500;

    public static IRuleBuilderOptions<T, string> ValidReason<T>(this IRuleBuilder<T, string> rule) =>
        rule.Must(r => r.Length is >= MinReason and <= MaxReason)
            .WithMessage($"The reason must be {MinReason} to {MaxReason} characters.");

    public static IRuleBuilderOptions<T, string> ValidRole<T>(this IRuleBuilder<T, string> rule) =>
        rule.Must(r => Roles.All.Contains(r)).WithMessage($"The role is one of: {string.Join(", ", Roles.All)}.");

    /// <summary>The form behind every admin reason: no spaces around, never null.</summary>
    public static string Clean(string? reason) => reason?.Trim() ?? string.Empty;
}

internal static class AdminRoutes
{
    public const string Users = "admin/users";

    /// <summary>Admin only, and the answers every admin route shares.</summary>
    public static RouteHandlerBuilder ForAdmins(this RouteHandlerBuilder route) =>
        route
            .WithTags("Admin: users")
            .RequireAuthorization(Policies.Admin)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

    public static RouteHandlerBuilder ForAdminAction(this RouteHandlerBuilder route) =>
        route.ForAdmins()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);
}
