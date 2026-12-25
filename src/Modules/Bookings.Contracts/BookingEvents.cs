namespace Bookings.Contracts;

/// <summary>
/// T1: a slot is held while the captain fills in the match. <see cref="Version"/> is the booking version after the
/// transition. The price is information only.
/// </summary>
public sealed record SlotHeldV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    long Version,
    Guid BookingId,
    Guid FieldId,
    Guid OwnerId,
    Guid HeldBy,
    DateTimeOffset PeriodStart,
    DateTimeOffset PeriodEnd,
    long PriceMinor,
    DateTimeOffset HoldExpiresAt);

/// <summary>
/// T3: a hold ran out without a match (timer <c>HoldExpired</c> or lazy expiry in <c>HoldSlot</c>).
/// </summary>
public sealed record BookingExpiredV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    long Version,
    Guid BookingId);
