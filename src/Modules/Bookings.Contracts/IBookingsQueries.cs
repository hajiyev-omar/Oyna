namespace Bookings.Contracts;

/// <summary>Read-only facade of Bookings for other modules.</summary>
public interface IBookingsQueries
{
    /// <summary>
    /// Periods nobody else can take now, overlapping the given one. A hint for showing free hours: only a hold decides.
    /// </summary>
    Task<IReadOnlyList<BusyPeriod>> GetBusyPeriodsAsync(
        IReadOnlyCollection<Guid> fieldIds,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken);

    /// <summary>A slot somebody holds or held for a match. Null when there is no such booking.</summary>
    Task<SlotHold?> GetHoldAsync(Guid bookingId, CancellationToken cancellationToken);

    /// <summary>The hold of this player that has not run out. Ask under the lock of the player: it counts as a match.</summary>
    Task<SlotHold?> GetLiveHoldOfAsync(Guid playerId, CancellationToken cancellationToken);
}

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
