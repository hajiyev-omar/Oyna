using Access.Contracts;
using Common.Identity;
using Identity.Data;
using Identity.Domain;
using Identity.Features;
using Microsoft.EntityFrameworkCore;

namespace Identity.Consumers;

/// <summary>
/// The role Staff follows the assignments of Access. The event only says that something changed: what is true now is read
/// under the admin lock, so events in the wrong order or twice end in the right role.
/// </summary>
internal sealed class StaffRole(IdentityDbContext db, IAccessQueries access, TimeProvider clock)
{
    public async Task HandleAsync(StaffChangedV1 message, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await AdminLock.TakeAsync(db, cancellationToken);

        // Only admin actions change a phone, and they wait for the lock.
        var phone = message.UserId is { } id
            ? await db.Users.Where(u => u.Id == id).Select(u => u.Phone).SingleAsync(cancellationToken)
            : message.Phone;
        await OtpLedger.LockAsync(db, phone, cancellationToken);   // VerifyCode may be creating the same account

        var now = clock.GetUtcNow();
        var user = await UserLock.ByPhoneAsync(db, phone, cancellationToken);
        if (user is null)
        {
            user = User.Register(Guid.NewGuid(), phone, now);
            db.Users.Add(user);
            db.UserRoles.Add(new UserRole { UserId = user.Id, Role = Roles.Player });
        }

        var role = await db.UserRoles.SingleOrDefaultAsync(r => r.UserId == user.Id && r.Role == Roles.Staff, cancellationToken);
        var works = await access.IsStaffAsync(user.Id, phone, cancellationToken);
        if (works != role is not null)
        {
            if (role is null)
            {
                db.UserRoles.Add(new UserRole { UserId = user.Id, Role = Roles.Staff });
            }
            else
            {
                db.UserRoles.Remove(role);
            }

            user.EndAccessTokens();   // the next refresh brings the new roles
            db.AdminActions.Add(new AdminAction
            {
                Id = message.EventId,
                AdminId = message.ChangedBy,
                UserId = user.Id,
                Action = works ? AdminActionType.RoleGranted : AdminActionType.RoleRevoked,
                Role = Roles.Staff,
                Reason = works ? "Added to the staff of a complex" : "Removed from the staff of the last complex",
                At = now,
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
