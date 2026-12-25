using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Common.Data;

/// <summary>
/// Advisory locks shared by Bookings and Matches, held until the end of the transaction. Everyone takes them in one order:
/// the player, the field, then the row of a match. So they cannot form a cycle.
/// </summary>
public static class Locks
{
    /// <summary>Whatever gives a player a hold or a seat: two of them in parallel would pass the limit of active matches.</summary>
    public static Task LockPlayerAsync(this DatabaseFacade database, Guid userId, CancellationToken cancellationToken) =>
        database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext({userId.ToString()}))", cancellationToken);

    /// <summary>Whatever takes a slot of a field, expires a hold or turns it into a match.</summary>
    public static Task LockFieldAsync(this DatabaseFacade database, Guid fieldId, CancellationToken cancellationToken) =>
        database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtext({"field:" + fieldId}))", cancellationToken);
}
