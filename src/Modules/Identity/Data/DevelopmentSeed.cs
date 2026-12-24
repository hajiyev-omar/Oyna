using Common.Identity;
using Identity.Domain;
using Microsoft.EntityFrameworkCore;

namespace Identity.Data;

/// <summary>The owner of the seeded complexes: a test number, so the code is <c>Identity:TestCode</c>.</summary>
internal static class DevelopmentSeed
{
    private const string OwnerPhone = "+994500000100";

    public static async Task<Guid> OwnerAsync(IdentityDbContext db, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Phone == OwnerPhone, cancellationToken);
        if (user is null)
        {
            user = User.Register(Guid.NewGuid(), OwnerPhone, now);
            db.Users.Add(user);
        }

        var roles = await db.UserRoles.Where(r => r.UserId == user.Id).Select(r => r.Role).ToListAsync(cancellationToken);
        foreach (var role in new[] { Roles.Player, Roles.Owner }.Except(roles))
        {
            db.UserRoles.Add(new UserRole { UserId = user.Id, Role = role });
        }

        await db.SaveChangesAsync(cancellationToken);
        return user.Id;
    }
}
