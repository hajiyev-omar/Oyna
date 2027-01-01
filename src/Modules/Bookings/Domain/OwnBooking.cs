namespace Bookings.Domain;

/// <summary>
/// The customer of an own booking. Only the owner and the managers of the complex see these fields: they never go into events, logs,
/// stored replies or answers to others.
/// </summary>
internal sealed class OwnBooking
{
    public const int MaxWeeks = 8;
    public const int MinMinutes = 60;
    public const int MaxMinutes = 12 * 60;
    public const int MaxDaysAhead = 60;

    public Guid BookingId { get; init; }

    /// <summary>The dates of one repeat.</summary>
    public Guid SeriesId { get; init; }

    public string CustomerName { get; init; } = null!;

    public string? CustomerPhone { get; init; }

    public string? Note { get; init; }
}
