using Matches.Contracts;
using Matches.Data;
using Matches.Domain;
using Microsoft.EntityFrameworkCore;

namespace Matches.Facade;

internal sealed class MatchesQueries(MatchesDbContext db, TimeProvider clock) : IMatchesQueries
{
    public async Task<IReadOnlyList<ActiveMatch>> GetActiveMatchesAsync(Guid playerId, CancellationToken cancellationToken) =>
        await db.ActiveMatchesOf(playerId, clock.GetUtcNow())
            .OrderBy(m => m.StartsAt)
            .Select(m => new ActiveMatch(
                m.Id, m.BookingId, m.StartsAt, m.EndsAt, m.ComplexName, m.FieldName, m.CaptainId == playerId))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlySet<Guid>> FindBookingsWithMatchAsync(
        IReadOnlyCollection<Guid> bookingIds, CancellationToken cancellationToken) =>
        await db.Matches.Where(m => bookingIds.Contains(m.BookingId))
            .Select(m => m.BookingId)
            .ToHashSetAsync(cancellationToken);

    public async Task<MatchRoster?> GetRosterAsync(Guid matchId, CancellationToken cancellationToken) =>
        (await RostersAsync(db.Matches.Where(m => m.Id == matchId), cancellationToken)).SingleOrDefault();

    public async Task<MatchRoster?> GetRosterOfBookingAsync(Guid bookingId, CancellationToken cancellationToken) =>
        (await RostersAsync(db.Matches.Where(m => m.BookingId == bookingId), cancellationToken)).SingleOrDefault();

    public Task<IReadOnlyList<MatchRoster>> FindRostersAsync(
        IReadOnlyCollection<Guid> fieldIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        RostersAsync(
            db.Matches.Where(m => fieldIds.Contains(m.FieldId) && m.StartsAt >= from && m.StartsAt < to
                && m.Status != MatchStatus.Cancelled),
            cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, BookedMatch>> GetOfBookingsAsync(
        IReadOnlyCollection<Guid> bookingIds, CancellationToken cancellationToken)
    {
        if (bookingIds.Count == 0)
        {
            return new Dictionary<Guid, BookedMatch>();
        }

        var rows = await db.Matches.AsNoTracking()
            .Where(m => bookingIds.Contains(m.BookingId))
            .Select(m => new
            {
                Match = m,
                Seats = db.Seats
                    .Where(s => s.MatchId == m.Id
                        && s.Status == (m.Status == MatchStatus.Cancelled ? SeatStatus.Released : SeatStatus.Taken))
                    .OrderBy(s => s.SeatNo)
                    .Select(s => new { s.PlayerId, s.EndedAt })
                    .ToList(),
            })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.Match.BookingId, r => new BookedMatch(
            r.Match.Id, r.Match.CaptainId, r.Match.Capacity, r.Match.GatherDeadline, r.Match.EntryOpensAt,
            r.Match.CancelReason?.ToString(), r.Seats.Max(s => s.EndedAt), [.. r.Seats.Select(s => s.PlayerId)]));
    }

    public async Task<IReadOnlyDictionary<Guid, int>> CountFinishedAsync(
        IReadOnlyCollection<Guid> playerIds, CancellationToken cancellationToken) =>
        await (from match in Over(clock.GetUtcNow())
               join seat in db.Seats on match.Id equals seat.MatchId
               where seat.Status == SeatStatus.Taken && playerIds.Contains(seat.PlayerId)
               group seat by seat.PlayerId)
            .Select(g => new { PlayerId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.PlayerId, g => g.Count, cancellationToken);

    public async Task<PlayerHistory> GetHistoryAsync(Guid playerId, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var finished = Over(now).Where(m => db.Seats.Any(s => s.MatchId == m.Id && s.PlayerId == playerId && s.Status == SeatStatus.Taken));
        var complaints = db.Disputes.AsNoTracking().Where(d => d.Kind == DisputeKind.Person && d.SecondPlayerId == playerId);

        // A cancelled match counts against who left late only when it failed because of them (F43).
        var left = await db.Matches.AsNoTracking()
            .Where(m => m.StartsAt >= since
                && (m.Status == MatchStatus.Cancelled ? m.WasFullLate && m.CancelReason == CancelReason.NotGathered : m.EndsAt <= now)
                && db.Seats.Any(s => s.MatchId == m.Id && s.PlayerId == playerId && s.IsLate))
            .Select(m => new { Match = m, Seats = db.Seats.Where(s => s.MatchId == m.Id).ToList() })
            .ToListAsync(cancellationToken);

        return new PlayerHistory(
            await finished.CountAsync(cancellationToken),
            await complaints.CountAsync(cancellationToken),
            [
                .. await finished.Where(m => m.StartsAt >= since)
                    .Select(m => new PlayerMatch(m.Id, m.StartsAt, m.ComplexName, false))
                    .ToListAsync(cancellationToken),
                .. left.Where(l => new Lobby(l.Match, l.Seats).LateLeavers.Contains(playerId))
                    .Select(l => new PlayerMatch(l.Match.Id, l.Match.StartsAt, l.Match.ComplexName, LeftLate: true)),
            ],
            await complaints.Where(d => d.OpenedAt >= since)
                .Join(db.Matches, d => d.MatchId, m => m.Id, (d, m) => new PlayerComplaint(
                    d.Id, d.OpenedAt, m.Id, m.StartsAt, m.ComplexName, d.Decision == null ? null : d.Decision.ToString()))
                .ToListAsync(cancellationToken));
    }

    public Task<int> CountOpenDisputesAsync(CancellationToken cancellationToken) =>
        db.Disputes.CountAsync(d => d.Decision == null, cancellationToken);

    private IQueryable<Match> Over(DateTimeOffset now) =>
        db.Matches.AsNoTracking().Where(m => m.Status != MatchStatus.Cancelled && m.EndsAt <= now);

    private async Task<IReadOnlyList<MatchRoster>> RostersAsync(IQueryable<Match> matches, CancellationToken cancellationToken)
    {
        // One statement, so a match and its seats are from the same moment.
        var rows = await matches.AsNoTracking()
            .OrderBy(m => m.StartsAt).ThenBy(m => m.Id)
            .Select(m => new
            {
                Match = m,
                Seats = db.Seats.Where(s => s.MatchId == m.Id && s.Status == SeatStatus.Taken)
                    .OrderBy(s => s.SeatNo)
                    .Select(s => new { s.Id, s.PlayerId, s.Side, s.Source })
                    .ToList(),
            })
            .ToListAsync(cancellationToken);
        return
        [
            .. rows.Select(r => new MatchRoster(
                r.Match.Id, r.Match.BookingId, r.Match.FieldId, r.Match.FieldName, r.Match.ComplexName, r.Match.Format,
                r.Match.CaptainId, r.Match.Status == MatchStatus.Cancelled, r.Match.StartsAt, r.Match.EndsAt, r.Match.EntryOpensAt,
                [.. r.Seats.Select(s => new RosterSeat(s.Id, s.PlayerId, s.Side?.ToString(), s.Source == SeatSource.WrittenIn))])),
        ];
    }
}

internal static class ActiveMatches
{
    /// <summary>A match counts until its end, also when the BookingEnded timer is late.</summary>
    public static IQueryable<Match> ActiveMatchesOf(this MatchesDbContext db, Guid playerId, DateTimeOffset now) =>
        db.Matches.AsNoTracking().Where(m => m.Status == MatchStatus.Active && m.EndsAt > now
            && db.Seats.Any(s => s.MatchId == m.Id && s.PlayerId == playerId && s.Status == SeatStatus.Taken));
}
