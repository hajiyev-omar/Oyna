using Access.Contracts;
using Access.Data;
using Access.Domain;
using Microsoft.EntityFrameworkCore;

namespace Access.Facade;

internal sealed class AccessQueries(AccessDbContext db) : IAccessQueries
{
    public Task<bool> IsStaffAsync(Guid userId, string phone, CancellationToken cancellationToken) =>
        db.Staff.AsNoTracking().WorkingAs(userId, phone).AnyAsync(cancellationToken);

    public async Task<IReadOnlyList<StaffPlace>> GetPlacesOfStaffAsync(
        Guid userId, string? phone, CancellationToken cancellationToken) =>
        await db.Staff.AsNoTracking().WorkingAs(userId, phone)
            .GroupBy(s => s.ComplexId)
            .Select(g => new StaffPlace(g.Key, g.Any(s => s.Role == StaffRole.Manager)))
            .ToListAsync(cancellationToken);

    public Task<bool> HasEnteredAsync(Guid matchId, Guid playerId, CancellationToken cancellationToken) =>
        db.CheckIns.Entries().AnyAsync(c => c.MatchId == matchId && c.PlayerId == playerId, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, MatchAttendance>> GetAttendanceAsync(
        IReadOnlyCollection<Guid> matchIds, CancellationToken cancellationToken)
    {
        if (matchIds.Count == 0)
        {
            return new Dictionary<Guid, MatchAttendance>();
        }

        var entries = await db.CheckIns.Entries()
            .Where(c => matchIds.Contains(c.MatchId))
            .OrderBy(c => c.DecidedAt).ThenBy(c => c.Id)
            .Select(c => new
            {
                c.MatchId, c.PlayerId, EnteredAt = c.DecidedAt!.Value, c.Method, c.ManualReason, c.IsOffline,
                StaffName = db.Staff.Where(s => s.Id == c.StaffId).Select(s => s.Name).Single(),
            })
            .ToListAsync(cancellationToken);
        var noShows = await db.NoShows.AsNoTracking()
            .Where(n => matchIds.Contains(n.MatchId) && n.VoidedAt == null)
            .Select(n => new { n.MatchId, n.PlayerId })
            .ToListAsync(cancellationToken);

        var (entriesOf, noShowsOf) = (entries.ToLookup(e => e.MatchId), noShows.ToLookup(n => n.MatchId, n => n.PlayerId));
        return matchIds.Distinct().ToDictionary(id => id, id => new MatchAttendance(
            [
                .. entriesOf[id].Select(e => new MatchEntry(
                    e.PlayerId, e.EnteredAt, e.Method.ToString(), e.ManualReason?.ToString(), e.IsOffline, e.StaffName)),
            ],
            [.. noShowsOf[id]]));
    }

    public async Task<IReadOnlyList<PlayerNoShow>> GetNoShowsOfAsync(Guid playerId, CancellationToken cancellationToken) =>
        await db.NoShows.AsNoTracking()
            .Where(n => n.PlayerId == playerId && n.VoidedAt == null)
            .OrderByDescending(n => n.StartsAt)
            .Select(n => new PlayerNoShow(n.MatchId, n.StartsAt))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, int>> CountNoShowsAsync(
        IReadOnlyCollection<Guid> playerIds, CancellationToken cancellationToken) =>
        await db.NoShows.AsNoTracking()
            .Where(n => playerIds.Contains(n.PlayerId) && n.VoidedAt == null)
            .GroupBy(n => n.PlayerId)
            .Select(g => new { PlayerId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.PlayerId, g => g.Count, cancellationToken);

    public async Task<IReadOnlySet<Guid>> GetPlayedComplexesAsync(
        Guid playerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var played = await (from entry in db.CheckIns.Entries()
                            join ticket in db.Tickets on entry.TicketId equals ticket.Id
                            where entry.PlayerId == playerId && entry.Method == CheckInMethod.Qr && ticket.ValidUntil <= now
                                && ticket.Status != TicketStatus.Revoked   // who entered cannot leave: the match was cancelled
                            select entry.ComplexId)
            .Distinct()
            .ToListAsync(cancellationToken);
        return played.ToHashSet();
    }
}
