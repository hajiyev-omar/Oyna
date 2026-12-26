using Access.Contracts;
using Access.Data;
using Microsoft.EntityFrameworkCore;

namespace Access.Facade;

internal sealed class AccessQueries(AccessDbContext db) : IAccessQueries
{
    public Task<bool> IsStaffAsync(Guid userId, string phone, CancellationToken cancellationToken) =>
        db.Staff.AsNoTracking().WorkingAs(userId, phone).AnyAsync(cancellationToken);

    public Task<bool> HasEnteredAsync(Guid matchId, Guid playerId, CancellationToken cancellationToken) =>
        db.CheckIns.Entries().AnyAsync(c => c.MatchId == matchId && c.PlayerId == playerId, cancellationToken);
}
