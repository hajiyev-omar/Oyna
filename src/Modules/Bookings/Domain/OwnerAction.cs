namespace Bookings.Domain;

internal enum OwnerActionType
{
    OwnBookingCreated,
    BookingCancelled,
    TimeClosed,
    ClosingUndone,
}

internal enum ActorRole
{
    Owner,
    Manager,
    Admin,
}

/// <summary>What was cancelled.</summary>
internal enum CancelTarget
{
    Match,
    Hold,
    Own,
}

internal sealed record Actor(Guid UserId, ActorRole Role);

/// <summary>
/// Append-only log of owners, managers and admins, saved in the same transaction as the change; a trigger refuses UPDATE, DELETE and
/// TRUNCATE. "Meydança ləğv etdi" counts its cancelled matches, also those of a closing. No data of customers.
/// </summary>
internal sealed class OwnerAction
{
    public Guid Id { get; init; }

    public OwnerActionType Action { get; init; }

    public Guid ActorId { get; init; }

    public ActorRole Role { get; init; }

    public Guid? BookingId { get; init; }

    /// <summary>Only for a cancellation.</summary>
    public CancelTarget? Target { get; init; }

    /// <summary>Also for a booking that was cancelled by a closing.</summary>
    public Guid? ClosingId { get; init; }

    public string? Reason { get; init; }

    public DateTimeOffset At { get; init; }

    public static OwnerAction Of(
        OwnerActionType action, Actor actor, DateTimeOffset now, Guid? bookingId = null, CancelTarget? target = null, Guid? closingId = null,
        string? reason = null) => new()
    {
        Id = Guid.NewGuid(),
        Action = action,
        ActorId = actor.UserId,
        Role = actor.Role,
        BookingId = bookingId,
        Target = target,
        ClosingId = closingId,
        Reason = reason,
        At = now,
    };
}
