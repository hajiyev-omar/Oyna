using NpgsqlTypes;

namespace Bookings.Domain;

/// <summary>Data shape of bookings.bookings (E1). Transitions and factories arrive with the features.</summary>
internal sealed class Booking
{
    private Booking()
    {
    }

    public Guid Id { get; private set; }

    public Guid FieldId { get; private set; }

    public Guid OwnerId { get; private set; }

    public BookingKind Kind { get; private set; }

    public Guid? HeldBy { get; private set; }

    /// <summary>tstzrange <c>[)</c>; bounds are UTC.</summary>
    public NpgsqlRange<DateTime> Period { get; private set; }

    public BookingStatus Status { get; private set; }

    public CancelReason? CancelReason { get; private set; }

    public long PriceMinor { get; private set; }

    public int CommissionBps { get; private set; }

    public DateTimeOffset? HoldExpiresAt { get; private set; }

    public DateTimeOffset? CollectionDeadline { get; private set; }

    public DateTimeOffset? FreeCancelUntil { get; private set; }

    /// <summary>Aggregate version, grows on every transition; goes into integration events.</summary>
    public long Version { get; private set; } = 1;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }
}

/// <summary>bookings.requests: one row per (user, RequestId), written in the same transaction as the change.</summary>
internal sealed class IdempotentRequest
{
    private IdempotentRequest()
    {
    }

    public Guid UserId { get; private set; }

    public Guid RequestId { get; private set; }

    public byte[] PayloadHash { get; private set; } = [];

    public int StatusCode { get; private set; }

    public string? Response { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
}
