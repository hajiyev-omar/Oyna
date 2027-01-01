using Bookings.Domain;
using Common.Data;
using Matches.Contracts;
using Microsoft.EntityFrameworkCore;
using SharedKernel;
using Wolverine.EntityFrameworkCore;

namespace Bookings.Data;

/// <summary>
/// T10: the owner, a manager or an admin cancels a booking. Everything runs under the lock of the field, which the captain and the
/// gathering timer hold too when they cancel the match, so of two cancellations one decides and the other hears who it was.
/// </summary>
internal sealed class BookingCancellation(
    BookingsDbContext db,
    IDbContextOutbox<BookingsDbContext> outbox,
    BookingTransitions transitions,
    IMatchesQueries matches,
    TimeProvider clock)
{
    /// <param name="kind">What the caller may cancel here. Null is everything except games.</param>
    /// <param name="withLater">For an own booking: also all later dates of its repeat.</param>
    public async Task<Result> RunAsync(
        Guid bookingId, BookingKind? kind, Actor actor, string? reason, CancellationToken cancellationToken, bool withLater = false)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var fieldId = await db.Bookings.Where(b => b.Id == bookingId).Select(b => b.FieldId).SingleOrDefaultAsync(cancellationToken);
        await db.Database.LockFieldAsync(fieldId, cancellationToken);

        if (await db.Bookings.AsNoTracking().SingleOrDefaultAsync(b => b.Id == bookingId, cancellationToken) is not { } booking)
        {
            return BookingErrors.BookingNotFound;
        }

        if (kind is not null && booking.Kind != kind && booking.Kind != BookingKind.Championship)
        {
            return BookingErrors.WrongKind;
        }

        var now = clock.GetUtcNow();
        var match = (await matches.GetOfBookingsAsync([bookingId], cancellationToken)).GetValueOrDefault(bookingId);
        if (CancellationRules.Check(booking, match, now) is not { } refused)
        {
            await CancelAsync(booking, match, actor, now, cancellationToken, reason);
        }
        else if (!await IsRepeatAsync(bookingId, actor, cancellationToken))
        {
            return refused;
        }

        if (withLater && await db.OwnBookings.AsNoTracking().SingleOrDefaultAsync(o => o.BookingId == bookingId, cancellationToken) is { } own)
        {
            foreach (var later in await db.OwnBookings.LaterThan(db, own.SeriesId, booking).ToListAsync(cancellationToken))
            {
                if (CancellationRules.Check(later, match: null, now) is null)
                {
                    await CancelAsync(later, match: null, actor, now, cancellationToken, reason);
                }
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await outbox.FlushOutgoingMessagesAsync();
        return Result.Success();
    }

    /// <summary>
    /// The transition, its event and its line in the log. Inside the transaction of the caller, under the lock of the field, after
    /// <see cref="CancellationRules.Check"/>.
    /// </summary>
    public async Task CancelAsync(
        Booking booking, BookedMatch? match, Actor actor, DateTimeOffset now, CancellationToken cancellationToken,
        string? reason = null, Closing? closing = null)
    {
        var target = booking.Kind == BookingKind.Own ? CancelTarget.Own : match is null ? CancelTarget.Hold : CancelTarget.Match;
        await transitions.CancelAsync(
            booking.Id, actor.Role == ActorRole.Admin ? CancelReason.ByAdmin : CancelReason.ByOwner, now, cancellationToken,
            note: target == CancelTarget.Own ? null : reason, closing?.Reason);
        db.Actions.Add(OwnerAction.Of(OwnerActionType.BookingCancelled, actor, now, booking.Id, target, closing?.Id, reason));
    }

    private Task<bool> IsRepeatAsync(Guid bookingId, Actor actor, CancellationToken cancellationToken) =>
        db.Actions.AnyAsync(
            a => a.BookingId == bookingId && a.Action == OwnerActionType.BookingCancelled && a.ActorId == actor.UserId, cancellationToken);
}

internal static class OwnBookingFilters
{
    /// <summary>The dates of the same repeat after this one that are not cancelled, by time.</summary>
    public static IQueryable<Booking> LaterThan(this IQueryable<OwnBooking> own, BookingsDbContext db, Guid seriesId, Booking booking)
    {
        var start = booking.Period.LowerBound;
        return own.Where(o => o.SeriesId == seriesId)
            .Join(db.Bookings, o => o.BookingId, b => b.Id, (_, b) => b)
            .AsNoTracking()
            .Where(b => b.Status == BookingStatus.Confirmed && b.Period.LowerBound > start)
            .OrderBy(b => b.Period.LowerBound);
    }
}
