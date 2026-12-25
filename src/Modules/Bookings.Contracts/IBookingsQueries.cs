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
}

/// <summary>Who took it and why stays inside Bookings: the reader shows it to anyone.</summary>
public sealed record BusyPeriod(Guid FieldId, DateTimeOffset StartsAt, DateTimeOffset EndsAt);
