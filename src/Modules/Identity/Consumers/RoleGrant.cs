using Common.Identity;
using Companies.Contracts;
using Fields.Contracts;
using Identity.Data;
using Identity.Domain;
using Identity.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Identity.Consumers;

/// <summary>
/// An approved application → the applicant gets its role (a field: Owner, a company: CompanyHr), under the same lock and
/// with the same log line as a grant by hand. The log line has the id of the event: a repeated event changes nothing,
/// also after an admin has taken the role away.
/// </summary>
internal sealed partial class RoleGrant(IdentityDbContext db, TimeProvider clock, ILogger<RoleGrant> logger)
{
    public Task HandleAsync(FieldApplicationApprovedV1 message, CancellationToken cancellationToken) =>
        GrantAsync(message.EventId, message.ApplicantId, Roles.Owner, message.ApprovedBy,
            $"Field application P-{message.Number} approved", cancellationToken);

    public Task HandleAsync(CompanyApplicationApprovedV1 message, CancellationToken cancellationToken) =>
        GrantAsync(message.EventId, message.ApplicantId, Roles.CompanyHr, message.ApprovedBy,
            $"Company application C-{message.Number} approved", cancellationToken);

    private async Task GrantAsync(
        Guid eventId, Guid userId, string role, Guid approvedBy, string reason, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await AdminLock.TakeAsync(db, cancellationToken);

        if (await db.AdminActions.AnyAsync(a => a.Id == eventId, cancellationToken))
        {
            return;
        }

        var user = await UserLock.ByIdAsync(db, userId, cancellationToken);
        if (user is null)
        {
            LogNoUser(logger, userId, role, reason);
            return;
        }

        if (await db.UserRoles.AnyAsync(r => r.UserId == user.Id && r.Role == role, cancellationToken))
        {
            return;
        }

        db.UserRoles.Add(new UserRole { UserId = user.Id, Role = role });
        user.EndAccessTokens();   // the next refresh brings the role
        db.AdminActions.Add(new AdminAction
        {
            Id = eventId,
            AdminId = approvedBy,
            UserId = user.Id,
            Action = AdminActionType.RoleGranted,
            Role = role,
            Reason = reason,
            At = clock.GetUtcNow(),
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "No user {UserId} to get the role {Role}: {Reason}")]
    private static partial void LogNoUser(ILogger logger, Guid userId, string role, string reason);
}
