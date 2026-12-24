using Common.Identity;
using Fields.Contracts;
using Identity.Data;
using Identity.Domain;
using Identity.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Identity.Consumers;

/// <summary>
/// FieldApplicationApprovedV1 → the applicant gets the role Owner, under the same lock and with the same log line as
/// a grant by hand. The log line has the id of the event: a repeated event changes nothing, also after an admin has
/// taken the role away.
/// </summary>
internal sealed partial class OwnerRole(IdentityDbContext db, TimeProvider clock, ILogger<OwnerRole> logger)
{
    public async Task GrantAsync(FieldApplicationApprovedV1 message, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await AdminLock.TakeAsync(db, cancellationToken);

        if (await db.AdminActions.AnyAsync(a => a.Id == message.EventId, cancellationToken))
        {
            return;
        }

        var user = await UserLock.ByIdAsync(db, message.ApplicantId, cancellationToken);
        if (user is null)
        {
            LogNoUser(logger, message.ApplicantId, message.Number);
            return;
        }

        if (await db.UserRoles.AnyAsync(r => r.UserId == user.Id && r.Role == Roles.Owner, cancellationToken))
        {
            return;
        }

        db.UserRoles.Add(new UserRole { UserId = user.Id, Role = Roles.Owner });
        user.EndAccessTokens();   // the next refresh brings the role
        db.AdminActions.Add(new AdminAction
        {
            Id = message.EventId,
            AdminId = message.ApprovedBy,
            UserId = user.Id,
            Action = AdminActionType.RoleGranted,
            Role = Roles.Owner,
            Reason = $"Field application P-{message.Number} approved",
            At = clock.GetUtcNow(),
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "No user {UserId} for the approved field application P-{Number}")]
    private static partial void LogNoUser(ILogger logger, Guid userId, long number);
}
