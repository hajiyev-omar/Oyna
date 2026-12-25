using Matches.Data;
using Matches.Domain;
using Microsoft.EntityFrameworkCore;

namespace Matches.Features;

/// <summary>A match in the lists of its player (M-24).</summary>
internal record MatchCard(
    Guid Id,
    string Status,
    string? CancelReason,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    FieldView Field,
    int Capacity,
    int TakenSeats,
    long PriceMinor,
    DateTimeOffset EntryOpensAt,
    bool IsCaptain)
{
    /// <summary>The query decides which matches and in which order.</summary>
    public static async Task<List<MatchCard>> LoadAsync(
        MatchesDbContext db, IQueryable<Match> matches, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var rows = await matches.AsNoTracking()
            .Select(m => new
            {
                Match = m,
                Taken = db.Seats.Count(s => s.MatchId == m.Id
                    && s.Status == (m.Status == MatchStatus.Cancelled ? SeatStatus.Released : SeatStatus.Taken)),
            })
            .ToListAsync(cancellationToken);
        return
        [
            .. rows.Select(r => new MatchCard(
                r.Match.Id,
                r.Match.StatusAt(now).ToString(),
                r.Match.CancelReason?.ToString(),
                r.Match.StartsAt,
                r.Match.EndsAt,
                FieldView.Of(r.Match),
                r.Match.Capacity,
                r.Taken,
                r.Match.PriceMinor,
                r.Match.EntryOpensAt,
                r.Match.CaptainId == userId)),
        ];
    }
}
