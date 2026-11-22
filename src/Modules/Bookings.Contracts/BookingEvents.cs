namespace Bookings.Contracts;

/// <summary>
/// T1: a slot is held while the group pays. Matches keeps a copy for <c>CreateMatch</c>; Payments opens the collection
/// with <c>target = PriceMinor</c>. <see cref="Version"/> is the booking version after the transition.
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
    int CommissionBps,
    DateTimeOffset HoldExpiresAt,
    DateTimeOffset CollectionDeadline,
    DateTimeOffset FreeCancelUntil);

/// <summary>
/// T3: a hold ran out before the group paid (timer <c>HoldExpired</c> or lazy expiry in <c>HoldSlot</c>).
/// Matches: S8, the match is cancelled. Payments: closes the collection and its payables.
/// </summary>
public sealed record BookingExpiredV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    long Version,
    Guid BookingId);
