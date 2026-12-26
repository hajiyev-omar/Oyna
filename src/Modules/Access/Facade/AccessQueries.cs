using Access.Contracts;
using Access.Data;
using Microsoft.EntityFrameworkCore;

namespace Access.Facade;

internal sealed class AccessQueries(AccessDbContext db) : IAccessQueries
{
    public Task<bool> IsStaffAsync(Guid userId, string phone, CancellationToken cancellationToken) =>
        db.Staff.AsNoTracking().WorkingAs(userId, phone).AnyAsync(cancellationToken);
}
