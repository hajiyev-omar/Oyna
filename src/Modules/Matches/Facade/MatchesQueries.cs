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
