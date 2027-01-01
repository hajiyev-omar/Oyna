using System.ComponentModel;
using Bookings.Data;
using Bookings.Domain;
using Common.Text;
using Fields.Contracts;
using Matches.Contracts;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Bookings.Features.Owner;

/// <summary>The dates of the form of O-04b, one a week.</summary>
internal sealed record OwnSlots(Guid FieldId, DateTimeOffset StartsAt, int Minutes, int Weeks)
{
    /// <summary>What needs no field. A customer at the desk plays from the half hour that is running.</summary>
    public Error? Check(DateTimeOffset now) =>
        Weeks is < 1 or > OwnBooking.MaxWeeks
            ? Error.Validation("Validation.Weeks", $"1 to {OwnBooking.MaxWeeks} dates.")
        : Minutes is < OwnBooking.MinMinutes or > OwnBooking.MaxMinutes || Minutes % Span.StepMinutes != 0 || !Span.IsOnStep(StartsAt)
            ? BookingErrors.InvalidPeriod
        : StartsAt < Span.CurrentStep(now) ? BookingErrors.InThePast
        : BakuTime.DateOf(StartsAt) > BakuTime.DateOf(now).AddDays(OwnBooking.MaxDaysAhead) ? BookingErrors.TooFarAhead
        : null;
}

internal sealed record OwnDate(
    DateTimeOffset StartsAt, DateTimeOffset EndsAt, [property: Description("Taken, Closed or OutsideOpeningHours; null is free")] string? Problem);

/// <param name="PriceMinor">Of one date by the price grid; null where an hour has no price.</param>
internal sealed record FoundDates(Guid OwnerId, long? PriceMinor, IReadOnlyList<OwnDate> Dates);

/// <summary>Which dates of an own booking are free. Final only under the lock of the field.</summary>
internal sealed class OwnDates(BookingsDbContext db, IFieldsQueries fields, IMatchesQueries matches)
{
    public const string Taken = "Taken";
    public const string Closed = "Closed";
    public const string OutsideOpeningHours = "OutsideOpeningHours";

    /// <summary>The field exists.</summary>
    public async Task<FoundDates> ReadAsync(OwnSlots slots, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var (ownerId, weekly, isActive) = (await fields.GetWeeklySlotsAsync(
            slots.FieldId, slots.StartsAt, slots.Minutes, slots.Weeks, cancellationToken))!;
        var all = new Span(weekly[0].StartsAt, weekly[^1].EndsAt);
        var closings = await db.Closings.ActiveIn([slots.FieldId], all).ToListAsync(cancellationToken);
        var busy = await BusyAsync(slots.FieldId, all, now, cancellationToken);
        return new FoundDates(
            ownerId,
            weekly[0].PriceMinor,
            [
                .. weekly.Select(w =>
                {
                    var time = new Span(w.StartsAt, w.EndsAt);
                    return new OwnDate(
                        w.StartsAt,
                        w.EndsAt,
                        !isActive ? Closed
                        : !w.IsOpen ? OutsideOpeningHours
                        : closings.Any(c => c.Time.Overlaps(time)) ? Closed
                        : busy.Any(b => b.Overlaps(time)) ? Taken
                        : null);
                }),
            ]);
    }

    /// <summary>What <c>ex_bookings_no_overlap</c> would refuse. An overdue hold is free unless its match is being saved.</summary>
    private async Task<List<Span>> BusyAsync(Guid fieldId, Span time, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var period = time.ToRange();
        var bookings = await db.Bookings.AsNoTracking()
            .Where(b => b.FieldId == fieldId && b.Period.Overlaps(period)
                && b.Status != BookingStatus.Cancelled && b.Status != BookingStatus.Expired)
            .Select(b => new { b.Id, b.Period, IsOverdue = b.Status == BookingStatus.Held && b.HoldExpiresAt <= now })
            .ToListAsync(cancellationToken);
        var saved = await matches.FindBookingsWithMatchAsync(
            [.. bookings.Where(b => b.IsOverdue).Select(b => b.Id)], cancellationToken);
        return [.. bookings.Where(b => !b.IsOverdue || saved.Contains(b.Id)).Select(b => Span.Of(b.Period))];
    }
}
