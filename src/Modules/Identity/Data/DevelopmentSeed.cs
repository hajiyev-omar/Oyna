using Common.Identity;
using Identity.Domain;
using Microsoft.EntityFrameworkCore;

namespace Identity.Data;

/// <summary>
/// The owner of the seeded complexes and the applicant of the seeded company: test numbers, so the code is
/// <c>Identity:TestCode</c>.
/// </summary>
internal static class DevelopmentSeed
{
    private const string OwnerPhone = "+994500000100";
    private const string CompanyApplicantPhone = "+994500000200";

    public static async Task<(Guid OwnerId, Guid CompanyApplicantId)> RunAsync(
        IdentityDbContext db, DateTimeOffset now, CancellationToken cancellationToken) =>
        (await UserAsync(db, OwnerPhone, [Roles.Player, Roles.Owner], now, cancellationToken),
            await UserAsync(db, CompanyApplicantPhone, [Roles.Player], now, cancellationToken));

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
