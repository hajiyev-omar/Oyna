using Identity.Contracts;
using Identity.Data;
using Identity.Domain;
using Microsoft.EntityFrameworkCore;

namespace Identity.Facade;

internal sealed class IdentityQueries(IdentityDbContext db, TimeProvider clock) : IIdentityQueries
{
    public Task<bool> IsSessionCurrentAsync(Guid userId, int sessionVersion, CancellationToken cancellationToken) =>
        db.Users.AsNoTracking()
            .Where(User.NotBlockedAt(clock.GetUtcNow()))
            .AnyAsync(u => u.Id == userId && u.SessionVersion == sessionVersion, cancellationToken);
}
