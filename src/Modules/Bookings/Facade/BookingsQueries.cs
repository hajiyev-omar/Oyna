using Bookings.Contracts;
using Bookings.Data;
using Bookings.Domain;
using Bookings.Features.Owner;
using Common.Text;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;

namespace Bookings.Facade;

internal sealed class BookingsQueries(BookingsDbContext db, OccupiedTime occupied, TimeProvider clock) : IBookingsQueries
{
    public async Task<IReadOnlyList<BusyPeriod>> GetBusyPeriodsAsync(
        IReadOnlyCollection<Guid> fieldIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var asked = new NpgsqlRange<DateTime>(from.UtcDateTime, true, to.UtcDateTime, false);

        // The statuses of ex_bookings_no_overlap. An overdue hold is free: HoldSlot expires it on the way.
        var periods = await db.Bookings.AsNoTracking()
            .Where(b => fieldIds.Contains(b.FieldId) && b.Period.Overlaps(asked))
            .Where(b => b.Status == BookingStatus.Confirmed
                        || b.Status == BookingStatus.Completed
                        || (b.Status == BookingStatus.Held && b.HoldExpiresAt > now))
            .Select(b => new { b.FieldId, b.Period })
            .ToListAsync(cancellationToken);

        // Closed hours are not for sale, also where a booking was and is not any more.
        var closed = await db.Closings.ActiveIn(fieldIds, new Span(from, to))
            .Select(c => new { c.FieldId, c.Period })
            .ToListAsync(cancellationToken);

        return [.. periods.Concat(closed).Select(b => new BusyPeriod(
            b.FieldId, new DateTimeOffset(b.Period.LowerBound), new DateTimeOffset(b.Period.UpperBound)))];
    }

    public Task<bool> IsCancelledAsync(Guid bookingId, CancellationToken cancellationToken) =>
        db.Bookings.AnyAsync(b => b.Id == bookingId && b.Status == BookingStatus.Cancelled, cancellationToken);

    public async Task<SlotHold?> GetHoldAsync(Guid bookingId, CancellationToken cancellationToken) =>
        ToHold(await db.Bookings.AsNoTracking()
            .SingleOrDefaultAsync(b => b.Id == bookingId && b.Kind == BookingKind.Match, cancellationToken));

    public async Task<SlotHold?> GetLiveHoldOfAsync(Guid playerId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return ToHold(await db.Bookings.AsNoTracking().SingleOrDefaultAsync(
            b => b.HeldBy == playerId && b.Status == BookingStatus.Held && b.HoldExpiresAt > now, cancellationToken));
    }

    public async Task<IReadOnlyList<ComingBooking>> GetComingAsync(
        IReadOnlyCollection<Guid> fieldIds, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var live = await occupied.ReadAsync(fieldIds, new Span(now, now.AddYears(5)), now, cancellationToken);
        return [.. live.Select(b => new ComingBooking(b.Booking.Id, b.Booking.FieldId, b.Kind, b.Booking.StartsAt, b.Booking.EndsAt))];
    }

    public async Task<BookingStats> GetStatsAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var today = BakuTime.DateOf(now);
        var month = new DateOnly(today.Year, today.Month, 1);
        var from = BakuTime.DayStart(month.AddMonths(-1));
        var to = BakuTime.DayStart(month.AddMonths(1));
        var weekAgo = now.ToUniversalTime().AddDays(-7);
        var monthAgo = BakuTime.MonthBefore(now);

        var days = await db.Database.SqlQuery<DayRow>($"""
                SELECT (lower(period) AT TIME ZONE 'Asia/Baku')::date AS day,
                       count(*)::int AS count,
                       (count(*) FILTER (WHERE created_at <= {weekAgo}))::int AS count_week_ago,
                       sum(price_minor)::bigint AS turnover,
                       coalesce(sum(price_minor) FILTER (WHERE created_at <= {monthAgo}), 0)::bigint AS turnover_month_ago
                FROM bookings.bookings
                WHERE kind = 'Match' AND status IN ('Confirmed', 'Completed') AND lower(period) >= {from} AND lower(period) < {to}
                GROUP BY 1
                """)
            .ToDictionaryAsync(d => d.Day, cancellationToken);

        return new BookingStats(
            days.GetValueOrDefault(today.AddDays(-7))?.CountWeekAgo ?? 0,
            days.Values.Where(d => d.Day >= month).Sum(d => d.Turnover),
            days.Values.Where(d => d.Day < month).Sum(d => d.TurnoverMonthAgo),
            [
                .. Enumerable.Range(0, today.Day).Select(month.AddDays)
                    .Select(day => new DayBookings(day, days.GetValueOrDefault(day)?.Count ?? 0)),
            ]);
    }

    private sealed record DayRow(DateOnly Day, int Count, int CountWeekAgo, long Turnover, long TurnoverMonthAgo);

    private static SlotHold? ToHold(Booking? booking) => booking is null ? null : new SlotHold(
        booking.Id,
        booking.FieldId,
        booking.HeldBy!.Value,
        booking.StartsAt,
        booking.EndsAt,
        booking.PriceMinor,
        booking.HoldExpiresAt!.Value,
        booking.Status == BookingStatus.Held);
}
