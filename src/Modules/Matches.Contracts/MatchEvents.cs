namespace Matches.Contracts;

/// <summary>A match was created from a held slot. Bookings: T2, the booking is confirmed.</summary>
/// <param name="Version">Version of the match, here and below.</param>
public sealed record MatchCreatedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    long Version,
    Guid MatchId,
    Guid BookingId,
    Guid CaptainId);

/// <summary>Matches has cancelled the match itself. Bookings: T9, the slot is free again.</summary>
/// <param name="Reason">ByCaptain or NotGathered.</param>
public sealed record MatchCancelledV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    long Version,
    Guid MatchId,
    Guid BookingId,
    string Reason);

/// <summary>S1: a player has a place. Access: issues the ticket. Carries what the ticket needs, so nobody asks back.</summary>
/// <param name="Source">Captain, Join, Request, Invite or WrittenIn.</param>
public sealed record SeatTakenV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    long Version,
    Guid SeatId,
    Guid MatchId,
    Guid BookingId,
    Guid PlayerId,
    string Source,
    Guid FieldId,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    DateTimeOffset EntryOpensAt);

/// <summary>S2 to S5: the place is free, or the match is cancelled. Access: revokes the ticket. Can overtake <see cref="SeatTakenV1"/>.</summary>
/// <param name="Reason">Left, Removed, Blocked or Cancelled.</param>
public sealed record SeatReleasedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    long Version,
    Guid SeatId,
    Guid MatchId,
    Guid BookingId,
    Guid PlayerId,
    string Reason,
    Guid FieldId,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    DateTimeOffset EntryOpensAt);
