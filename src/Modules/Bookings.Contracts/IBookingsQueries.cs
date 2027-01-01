namespace Bookings.Contracts;

/// <summary>Read-only facade of Bookings for other modules.</summary>
public interface IBookingsQueries
{
    /// <summary>
    /// Periods nobody else can take now, closed time too, overlapping the given one. A hint for showing free hours: only a hold decides.
    /// </summary>
    Task<IReadOnlyList<BusyPeriod>> GetBusyPeriodsAsync(
        IReadOnlyCollection<Guid> fieldIds,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken);

    /// <summary>A slot somebody holds or held for a match. Null when there is no such booking.</summary>
    Task<SlotHold?> GetHoldAsync(Guid bookingId, CancellationToken cancellationToken);

    /// <summary>
    /// Whether the owner, an admin or somebody else has cancelled it. Under the lock of the field the answer is final: whoever cancels a
    /// booking holds the same lock.
    /// </summary>
    Task<bool> IsCancelledAsync(Guid bookingId, CancellationToken cancellationToken);

    /// <summary>The hold of this player that has not run out. Ask under the lock of the player: it counts as a match.</summary>
    Task<SlotHold?> GetLiveHoldOfAsync(Guid playerId, CancellationToken cancellationToken);

    /// <summary>
    /// Everything that takes time of these fields and is not over, by time. Under the lock of a field the answer about it is final.
    /// </summary>
    Task<IReadOnlyList<ComingBooking>> GetComingAsync(IReadOnlyCollection<Guid> fieldIds, CancellationToken cancellationToken);

    /// <summary>
    /// The numbers of the admin dashboard. Only confirmed and played bookings of matches, each on the Baku day when play starts.
    /// </summary>
    Task<BookingStats> GetStatsAsync(DateTimeOffset now, CancellationToken cancellationToken);
}

/// <param name="TodayBefore">The same weekday last week, only what was booked by this time a week ago.</param>
/// <param name="TurnoverMinor">Prices of the whole month, coming days too, in qəpik.</param>
/// <param name="TurnoverBefore">The whole month before, only what was booked by this day and time of it.</param>
/// <param name="Days">Every day from the 1st until today, the last one is today.</param>
public sealed record BookingStats(
    int TodayBefore, long TurnoverMinor, long TurnoverBefore, IReadOnlyList<DayBookings> Days);

public sealed record DayBookings(DateOnly Date, int Count);

/// <param name="Kind">Held, Match, Own or Game. Who it is stays inside Bookings.</param>
public sealed record ComingBooking(Guid BookingId, Guid FieldId, string Kind, DateTimeOffset StartsAt, DateTimeOffset EndsAt);

/// <param name="IsHeld">Still waiting for its match. Compare <paramref name="HoldExpiresAt"/> with the clock too.</param>
public sealed record SlotHold(
    Guid BookingId,
    Guid FieldId,
    Guid HeldBy,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    long PriceMinor,
    DateTimeOffset HoldExpiresAt,
    bool IsHeld);

/// <summary>Who took it and why stays inside Bookings: the reader shows it to anyone.</summary>
public sealed record BusyPeriod(Guid FieldId, DateTimeOffset StartsAt, DateTimeOffset EndsAt);
