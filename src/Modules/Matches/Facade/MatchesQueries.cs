using Matches.Contracts;
using Matches.Data;
using Matches.Domain;
using Microsoft.EntityFrameworkCore;

namespace Matches.Facade;

internal sealed class MatchesQueries(MatchesDbContext db, TimeProvider clock) : IMatchesQueries
{
    public async Task<IReadOnlyList<ActiveMatch>> GetActiveMatchesAsync(Guid playerId, CancellationToken cancellationToken) =>
        await db.ActiveMatchesOf(playerId, clock.GetUtcNow())
            .Select(m => new ActiveMatch(m.Id, m.BookingId, m.StartsAt, m.EndsAt))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlySet<Guid>> FindBookingsWithMatchAsync(
        IReadOnlyCollection<Guid> bookingIds, CancellationToken cancellationToken) =>
        await db.Matches.Where(m => bookingIds.Contains(m.BookingId))
            .Select(m => m.BookingId)
            .ToHashSetAsync(cancellationToken);
}

internal static class ActiveMatches
{
    /// <summary>A match counts until its end, also when the BookingEnded timer is late.</summary>
    public static IQueryable<Match> ActiveMatchesOf(this MatchesDbContext db, Guid playerId, DateTimeOffset now) =>
        db.Matches.AsNoTracking().Where(m => m.Status == MatchStatus.Active && m.EndsAt > now
            && db.Seats.Any(s => s.MatchId == m.Id && s.PlayerId == playerId && s.Status == SeatStatus.Taken));
}
