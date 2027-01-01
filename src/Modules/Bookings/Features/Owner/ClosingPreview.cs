using System.ComponentModel;
using Bookings.Data;
using Bookings.Domain;
using Common.Text;
using Fields.Contracts;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;
using SharedKernel;

namespace Bookings.Features.Owner;

internal sealed record ClosingPeriod(Guid FieldId, DateTimeOffset StartsAt, DateTimeOffset EndsAt)
{
    public Span Time => new(StartsAt.ToUniversalTime(), EndsAt.ToUniversalTime());

    public Error? Check(DateTimeOffset now) =>
        EndsAt <= StartsAt || !Span.IsOnStep(StartsAt) || !Span.IsOnStep(EndsAt) ? BookingErrors.InvalidPeriod
        : StartsAt < Span.CurrentStep(now) ? BookingErrors.InThePast
        : EndsAt > now.AddDays(Closing.MaxDaysAhead) ? BookingErrors.TooFarAhead
        : null;
}

/// <summary>A booking in the period that is being closed.</summary>
/// <param name="CustomerPhone">Nobody tells the customer of an own booking except the owner.</param>
internal sealed record Affected(
    Guid BookingId,
    [property: Description("Held, Match, Own or Game")] string Kind,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    bool CanBeCancelled,
    [property: Description("Game or Started: why it stays in any case")] string? Stays,
    string? CaptainName,
    int? Players,
    string? CustomerName,
    string? CustomerPhone,
    GameDto? Game);

/// <summary>What is in the period (O-06). Final only under the lock of the field.</summary>
internal sealed class ClosingPreview(BookingsDbContext db, OccupiedTime occupied, IFieldsQueries fields, IPlayersQueries players)
{
    /// <summary>A closing without any open hour would be seen nowhere and close nothing.</summary>
    public async Task<bool> HasOpenHoursAsync(Guid complexId, Span time, CancellationToken cancellationToken)
    {
        var schedule = (await fields.GetScheduleAsync(
            complexId, BakuTime.DateOf(time.From).AddDays(-1), BakuTime.DateOf(time.To), cancellationToken))!;
        return schedule.Days.Any(d => d is { OpensAt: { } opens, ClosesAt: { } closes } && time.Overlaps(new Span(opens, closes)));
    }

    public static bool CanBeCancelled(LiveBooking live, DateTimeOffset now) =>
        CancellationRules.Check(live.Booking, live.Match, now) is null;

    public async Task<IReadOnlyList<Affected>> DescribeAsync(
        IReadOnlyList<LiveBooking> live, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var captains = await players.GetSummariesAsync(
            [.. live.Select(b => b.Match?.CaptainId).OfType<Guid>().Distinct()], cancellationToken);
        var ids = live.Select(b => b.Booking.Id).ToList();
        var own = await db.OwnBookings.AsNoTracking()
            .Where(o => ids.Contains(o.BookingId)).ToDictionaryAsync(o => o.BookingId, cancellationToken);
        var games = await occupied.GamesAsync(live.Select(b => b.Booking), cancellationToken);
        return
        [
            .. live.Select(b =>
            {
                var customer = own.GetValueOrDefault(b.Booking.Id);
                var can = CanBeCancelled(b, now);
                return new Affected(
                    b.Booking.Id,
                    b.Booking.Kind switch
                    {
                        BookingKind.Own => "Own",
                        BookingKind.Championship => "Game",
                        _ => b.IsHold ? "Held" : "Match",
                    },
                    b.Booking.StartsAt,
                    b.Booking.EndsAt,
                    can,
                    can ? null : b.Booking.Kind == BookingKind.Championship ? "Game" : "Started",
                    b.Match is null ? null : captains.GetValueOrDefault(b.Match.CaptainId)?.Name,
                    b.Match?.Players.Count,
                    customer?.CustomerName,
                    customer?.CustomerPhone,
                    GameDto.Of(games.GetValueOrDefault(b.Booking.Id)));
            }),
        ];
    }
}
