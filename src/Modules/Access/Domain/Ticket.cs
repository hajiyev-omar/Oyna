namespace Access.Domain;

internal enum TicketStatus
{
    /// <summary>The player has no photo yet, so nobody could compare the face.</summary>
    Pending,
    Issued,
    Revoked,
}

internal enum RevokeReason
{
    Left,
    Removed,
    Blocked,
    Cancelled,
}

/// <summary>One for every seat, also for one that was given up before the ticket was made.</summary>
internal sealed class Ticket
{
    public Guid Id { get; init; }

    public Guid SeatId { get; init; }

    public Guid MatchId { get; init; }

    public Guid BookingId { get; init; }

    public Guid FieldId { get; init; }

    public Guid ComplexId { get; init; }

    public Guid PlayerId { get; init; }

    public TicketStatus Status { get; init; }

    public DateTimeOffset StartsAt { get; init; }

    public DateTimeOffset ValidFrom { get; init; }

    public DateTimeOffset ValidUntil { get; init; }

    /// <summary>The key of <c>Access:TicketKeys</c> behind the secret of this ticket.</summary>
    public short? KeyId { get; init; }

    public RevokeReason? RevokeReason { get; init; }

    public DateTimeOffset? RevokedAt { get; init; }

    public DateTimeOffset CreatedAt { get; init; }
}
