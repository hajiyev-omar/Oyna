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

    /// <summary>For people: <c>#B-80001</c>.</summary>
    public long Number { get; private set; }

    public Guid FieldId { get; private set; }

    public Guid OwnerId { get; private set; }

    public BookingKind Kind { get; private set; }

    public Guid? HeldBy { get; private set; }

    /// <summary>tstzrange <c>[)</c>; bounds are UTC.</summary>
    public NpgsqlRange<DateTime> Period { get; private set; }

    public BookingStatus Status { get; private set; }

    public CancelReason? CancelReason { get; private set; }

    public long PriceMinor { get; private set; }

    public DateTimeOffset? HoldExpiresAt { get; private set; }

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
        PlatformSettings settings)
    {
        // Everything stored is UTC: Npgsql refuses a timestamptz with a non-zero offset.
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
            HoldExpiresAt = now.AddMinutes(settings.HoldMinutes),
            Version = 1,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    /// <summary>T12: the hour of a game.</summary>
    public static Booking ForGame(
        Guid id, Guid fieldId, Guid ownerId, DateTimeOffset startsAt, DateTimeOffset endsAt, long priceMinor, DateTimeOffset now) =>
        Confirmed(BookingKind.Championship, id, fieldId, ownerId, startsAt, endsAt, priceMinor, now);

    /// <summary>T14: one date of an own booking.</summary>
    public static Booking ForOwner(
        Guid id, Guid fieldId, Guid ownerId, DateTimeOffset startsAt, DateTimeOffset endsAt, long priceMinor, DateTimeOffset now) =>
        Confirmed(BookingKind.Own, id, fieldId, ownerId, startsAt, endsAt, priceMinor, now);

    /// <summary>Nobody fills in the form of a match, so it is not held first.</summary>
    private static Booking Confirmed(
        BookingKind kind, Guid id, Guid fieldId, Guid ownerId, DateTimeOffset startsAt, DateTimeOffset endsAt, long priceMinor,
        DateTimeOffset now) => new()
    {
        Id = id,
        FieldId = fieldId,
        OwnerId = ownerId,
        Kind = kind,
        Period = new NpgsqlRange<DateTime>(startsAt.UtcDateTime, true, endsAt.UtcDateTime, false),
        Status = BookingStatus.Confirmed,
        PriceMinor = priceMinor,
        Version = 1,
        CreatedAt = now.ToUniversalTime(),
        UpdatedAt = now.ToUniversalTime(),
    };
}
