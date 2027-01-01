using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Common.Data;

/// <summary>
/// Advisory locks shared by Bookings, Matches and Fields, held until the end of the transaction. Everyone takes them in one order:
/// the player, the field, then the row of a match. Fields locks the row of the complex first and then its fields by id; nobody who holds a
/// field waits for a complex. So they cannot form a cycle.
/// </summary>
public static class Locks
{
    /// <summary>Whatever gives a player a hold or a seat: two of them in parallel would pass the limit of active matches.</summary>
    public static Task LockPlayerAsync(this DatabaseFacade database, Guid userId, CancellationToken cancellationToken) =>
        database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext({userId.ToString()}))", cancellationToken);

    /// <summary>Whatever takes a slot of a field, expires a hold or turns it into a match, and whatever decides what the field sells.</summary>
    public static Task LockFieldAsync(this DatabaseFacade database, Guid fieldId, CancellationToken cancellationToken) =>
        database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtext({"field:" + fieldId}))", cancellationToken);
}
