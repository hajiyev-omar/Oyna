using Access.Data;
using Access.Domain;
using Fields.Contracts;
using Matches.Contracts;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;

namespace Access.Features.Scanner;

/// <summary>The body of docs/api/access.yaml <c>Day</c>.</summary>
internal sealed record DayDto(
    Guid ComplexId,
    string ComplexName,
    DateOnly Date,
    DateTimeOffset EndsAt,
    IReadOnlyList<DayField> Fields,
    IReadOnlyList<DayMatch> Matches,
    DateTimeOffset ServerTime);

internal sealed record DayField(Guid Id, string Name);

internal sealed record DayMatch(
    Guid Id,
    Guid FieldId,
    string FieldName,
    string Format,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    DateTimeOffset EntryOpensAt,
    string CaptainName,
    int TakenSeats,
    int Entered,
    IReadOnlyList<DayPlayer> Players);

/// <param name="Ticket">Only in the offline list.</param>
internal sealed record DayPlayer(
    Guid Id, string Name, string Position, string? Side, bool HasPhoto, DateTimeOffset? EnteredAt, DayTicket? Ticket);

internal sealed record DayTicket(Guid Id, string Secret);

/// <summary>The working day of a complex: its matches and who may come in.</summary>
internal sealed class ScannerDays(
    AccessDbContext db, IMatchesQueries matches, IPlayersQueries players, TicketCodes codes, TimeProvider clock)
{
    /// <summary>A match that goes over the end of the day is looked for a little outside of it.</summary>
    private static readonly TimeSpan Margin = TimeSpan.FromHours(6);

    public async Task<IReadOnlyList<MatchRoster>> TodayAsync(
        IReadOnlyCollection<Guid> fieldIds, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var day = WorkingDay.Of(now);
        var found = await matches.FindRostersAsync(fieldIds, day.From - Margin, day.To + Margin, cancellationToken);
        return [.. found.Where(m => WorkingDay.IsToday(m.StartsAt, m.EntryOpensAt, m.EndsAt, now))];
    }

    public async Task<DayDto> LoadAsync(ComplexCard complex, bool withTickets, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var today = await TodayAsync([.. complex.Fields.Select(f => f.Id)], now, cancellationToken);
        var summaries = await players.GetSummariesAsync(
            [.. today.SelectMany(m => m.Seats.Select(s => s.PlayerId).Append(m.CaptainId)).Distinct()], cancellationToken);

        var bookingIds = today.Select(m => m.BookingId).ToArray();
        var entries = await db.CheckIns.Entries()
            .Where(c => bookingIds.Contains(c.BookingId))
            .ToDictionaryAsync(c => (c.BookingId, c.PlayerId), c => c.DecidedAt, cancellationToken);
        var seatIds = withTickets ? today.SelectMany(m => m.Seats.Select(s => s.SeatId)).ToArray() : [];
        var tickets = await db.Tickets.AsNoTracking()
            .Where(t => seatIds.Contains(t.SeatId) && t.Status == TicketStatus.Issued)
            .ToDictionaryAsync(t => t.SeatId, t => new DayTicket(t.Id, codes.SecretOf(t.Id, t.KeyId!.Value)), cancellationToken);

        var day = WorkingDay.Of(now);
        return new DayDto(
            complex.Id, complex.Name, day.Date, day.To, [.. complex.Fields.Select(f => new DayField(f.Id, f.Name))],
            [.. today.Select(ToMatch)], now);

        DayMatch ToMatch(MatchRoster match)
        {
            var guests = match.Seats.Select(seat =>
            {
                var player = summaries[seat.PlayerId];
                return new DayPlayer(
                    seat.PlayerId, player.Name, player.Position, seat.Side, player.HasPhoto,
                    entries.GetValueOrDefault((match.BookingId, seat.PlayerId)), tickets.GetValueOrDefault(seat.SeatId));
            }).ToList();
            return new DayMatch(
                match.MatchId, match.FieldId, match.FieldName, match.Format, match.StartsAt, match.EndsAt, match.EntryOpensAt,
                summaries[match.CaptainId].Name, guests.Count, guests.Count(g => g.EnteredAt is not null), guests);
        }
    }
}
