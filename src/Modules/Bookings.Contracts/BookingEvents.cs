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

/// <summary>T9, T10, T11: the slot is free again. Matches: S4, a match that is still active is cancelled.</summary>
/// <param name="Reason">ByCaptain, NotGathered, ByOwner or ByAdmin.</param>
/// <param name="Note">What the owner or the admin wrote for the players. Null for other reasons and for closed time.</param>
/// <param name="ClosingReason">Repair, OwnUse or Other: the owner has closed this time. Otherwise null.</param>
public sealed record BookingCancelledV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    long Version,
    Guid BookingId,
    string Reason,
    string? Note = null,
    string? ClosingReason = null);

/// <summary>T8: the time of a confirmed booking is over. Matches: the match is finished.</summary>
public sealed record BookingCompletedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    long Version,
    Guid BookingId,
    Guid OwnerId);

/// <summary>T12: the hour belongs to the game of a championship, and the one it had before is free.</summary>
/// <param name="Version">Number of the request that is answered.</param>
public sealed record GameSlotTakenV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    long Version,
    Guid GameId,
    Guid BookingId);

/// <summary>The game cannot have the hour and keeps the one it had.</summary>
/// <param name="Version">Number of the request that is answered.</param>
/// <param name="Reason">SlotTaken, FieldNotSuitable, OutsideOpeningHours or TooFarAhead.</param>
public sealed record GameSlotRefusedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    long Version,
    Guid GameId,
    string Reason);
