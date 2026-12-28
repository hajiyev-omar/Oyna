using Access.Contracts;
using Common.Identity;
using Identity.Data;
using Identity.Domain;
using Identity.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Identity.Consumers;

/// <summary>
/// The automatic block of A-16. An admin takes it away like any other. It never shortens a block that is there already, and it
/// leaves admins alone.
/// </summary>
internal sealed class NoShowBlock(IdentityDbContext db, UserBlocks blocks, IOptions<IdentityOptions> options, TimeProvider clock)
{
    public async Task HandleAsync(NoShowLimitReachedV1 message, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await AdminLock.TakeAsync(db, cancellationToken);
        var phone = await db.Users.Where(u => u.Id == message.PlayerId).Select(u => u.Phone).SingleOrDefaultAsync(cancellationToken);
        if (phone is null || await db.AdminActions.AnyAsync(a => a.Id == message.EventId, cancellationToken))
        {
            return;
        }

        await OtpLedger.LockAsync(db, phone, cancellationToken);
        var user = (await UserLock.ByIdAsync(db, message.PlayerId, cancellationToken))!;
        var now = clock.GetUtcNow();
        var until = now.AddDays(options.Value.NoShowBlockDays);
        if ((user.IsBlockedAt(now) && (user.BlockedUntil is null || user.BlockedUntil >= until))
            || await db.UserRoles.AnyAsync(r => r.UserId == user.Id && r.Role == Roles.Admin, cancellationToken))
        {
            return;
        }

        var reason = $"Did not come to {message.NoShows} matches in 30 days";
        await blocks.BlockAsync(user, reason, until, removeFromMatches: true, now, cancellationToken, message.NoShows);
        db.AdminActions.Add(new AdminAction
        {
            Id = message.EventId,
            AdminId = null,
            UserId = user.Id,
            Action = AdminActionType.Blocked,
            Reason = reason,
            At = now,
            BlockedUntil = until,
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await blocks.FlushAsync();
    }
}
