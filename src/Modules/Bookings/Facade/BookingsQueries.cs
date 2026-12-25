using Bookings.Contracts;
using Bookings.Data;
using Bookings.Domain;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;

namespace Bookings.Facade;

internal sealed class BookingsQueries(BookingsDbContext db, TimeProvider clock) : IBookingsQueries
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

        return [.. periods.Select(b => new BusyPeriod(
            b.FieldId, new DateTimeOffset(b.Period.LowerBound), new DateTimeOffset(b.Period.UpperBound)))];
    }

    public async Task<SlotHold?> GetHoldAsync(Guid bookingId, CancellationToken cancellationToken) =>
        ToHold(await db.Bookings.AsNoTracking()
            .SingleOrDefaultAsync(b => b.Id == bookingId && b.Kind == BookingKind.Match, cancellationToken));

    public async Task<SlotHold?> GetLiveHoldOfAsync(Guid playerId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return ToHold(await db.Bookings.AsNoTracking().SingleOrDefaultAsync(
            b => b.HeldBy == playerId && b.Status == BookingStatus.Held && b.HoldExpiresAt > now, cancellationToken));
    }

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
