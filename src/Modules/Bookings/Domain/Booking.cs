using NpgsqlTypes;
using Settings.Contracts;
using SharedKernel;

namespace Bookings.Domain;

/// <summary>Data shape of bookings.bookings (E1). Transitions and factories arrive with the features.</summary>
internal sealed class Booking
{
    /// <summary>Timers fire this long after the deadline the user sees (CLAUDE.md rule 8, timer table of the core document).</summary>
    public static readonly TimeSpan TimerDelay = TimeSpan.FromSeconds(60);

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

    public DateTimeOffset StartsAt => new(DateTime.SpecifyKind(Period.LowerBound, DateTimeKind.Utc));

    public DateTimeOffset EndsAt => new(DateTime.SpecifyKind(Period.UpperBound, DateTimeKind.Utc));

    /// <summary>
    /// The lead-time guard on its own, so that HoldSlot can apply it before any lock or insert.
    /// A slot must start at least <see cref="PlatformSettings.MinLeadMinutes"/> from now (inclusive).
    /// </summary>
    public static Error? CheckLeadTime(DateTimeOffset startsAt, DateTimeOffset now, PlatformSettings settings) =>
        startsAt < now.AddMinutes(settings.MinLeadMinutes) ? BookingErrors.TooCloseToStart : null;

    /// <summary>T1: a new booking in <see cref="BookingStatus.Held"/>. Timing values are copied from the settings.</summary>
    public static Result<Booking> Hold(
        Guid id,
        Guid fieldId,
        Guid ownerId,
        Guid heldBy,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        long priceMinor,
        DateTimeOffset now,
        PlatformSettings settings,
        BookingsOptions options)
    {
        // Everything stored is UTC: Npgsql refuses a timestamptz with a non-zero offset, and values derived
        // from the start (deadline, free cancellation) would inherit the client's offset.
        startsAt = startsAt.ToUniversalTime();
        endsAt = endsAt.ToUniversalTime();
        now = now.ToUniversalTime();

        if (endsAt <= startsAt)
        {
            return BookingErrors.InvalidPeriod;
        }

        if (CheckLeadTime(startsAt, now, settings) is { } tooLate)
        {
            return tooLate;
        }

        // F1: collection_deadline = max(start - lead, created + late window). Always before start because
        // the lowest minimum lead is longer than the late window.
        var deadline = Max(startsAt.AddHours(-options.CollectionLeadHours), now.AddMinutes(options.LateCollectionMinutes));

        return new Booking
        {
            Id = id,
            FieldId = fieldId,
            OwnerId = ownerId,
            Kind = BookingKind.Match,
            HeldBy = heldBy,
            Period = new NpgsqlRange<DateTime>(startsAt.UtcDateTime, true, endsAt.UtcDateTime, false),
            Status = BookingStatus.Held,
            PriceMinor = priceMinor,
            CommissionBps = options.CommissionBps,
            HoldExpiresAt = now.AddMinutes(settings.HoldMinutes),
            CollectionDeadline = deadline,
            FreeCancelUntil = startsAt.AddHours(-settings.FreeCancellationHours),
            Version = 1,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a >= b ? a : b;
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

    public static IdempotentRequest Create(
        Guid userId, Guid requestId, byte[] payloadHash, int statusCode, string response, DateTimeOffset now) => new()
    {
        UserId = userId,
        RequestId = requestId,
        PayloadHash = payloadHash,
        StatusCode = statusCode,
        Response = response,
        CreatedAt = now,
    };
}
