using Common.Identity;
using Identity.Domain;
using Microsoft.EntityFrameworkCore;

namespace Identity.Data;

/// <summary>
/// The owner and the staff of the seeded complexes, the applicant of the seeded company and the seeded players: test numbers, so
/// the code is <c>Identity:TestCode</c>.
/// </summary>
internal static class DevelopmentSeed
{
    private const string OwnerPhone = "+994500000100";
    private const string CompanyApplicantPhone = "+994500000200";
    private const string PlayerPhonePrefix = "+9945000003";   // 00 to 19
    private const int PlayerCount = 20;
    private static readonly string[] StaffPhones = ["+994500000400", "+994500000401"];   // a scanner and a manager

    public static async Task<(Guid OwnerId, Guid CompanyApplicantId, IReadOnlyList<Guid> PlayerIds)> RunAsync(
        IdentityDbContext db, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var ownerId = await UserAsync(db, OwnerPhone, [Roles.Player, Roles.Owner], now, cancellationToken);
        var applicantId = await UserAsync(db, CompanyApplicantPhone, [Roles.Player], now, cancellationToken);
        var playerIds = new List<Guid>();
        for (var i = 0; i < PlayerCount; i++)
        {
            playerIds.Add(await UserAsync(db, $"{PlayerPhonePrefix}{i:D2}", [Roles.Player], now, cancellationToken));
        }

        foreach (var phone in StaffPhones)
        {
            await UserAsync(db, phone, [Roles.Player, Roles.Staff], now, cancellationToken);
        }

        return (ownerId, applicantId, playerIds);
    }

    private static async Task<Guid> UserAsync(
        IdentityDbContext db, string phone, string[] needed, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Phone == phone, cancellationToken);
        if (user is null)
        {
            user = User.Register(Guid.NewGuid(), phone, now);
            db.Users.Add(user);
        }

        var roles = await db.UserRoles.Where(r => r.UserId == user.Id).Select(r => r.Role).ToListAsync(cancellationToken);
        foreach (var role in needed.Except(roles))
        {
            db.UserRoles.Add(new UserRole { UserId = user.Id, Role = role });
        }

        await db.SaveChangesAsync(cancellationToken);
        return user.Id;
    }
}
