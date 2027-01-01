namespace Access.Domain;

internal enum StaffRole
{
    Scanner,

    /// <summary>Can scan too, and works with the calendar and own bookings in Bookings.</summary>
    Manager,
}

/// <summary>One person at one complex. A removed row stays for the entries it made; adding the person again is a new row.</summary>
internal sealed class StaffMember
{
    private StaffMember()
    {
    }

    public Guid Id { get; private set; }

    public Guid ComplexId { get; private set; }

    public string Phone { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    public StaffRole Role { get; private set; }

    /// <summary>Set by the first request of the scanner: from then on the person counts, whatever their number is.</summary>
    public Guid? UserId { get; private set; }

    public DateTimeOffset AddedAt { get; private set; }

    public DateTimeOffset? RemovedAt { get; private set; }

    public DateTimeOffset? LastActiveAt { get; private set; }

    public int Version { get; private set; }

    public static StaffMember Add(Guid complexId, string phone, string name, StaffRole role, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        ComplexId = complexId,
        Phone = phone,
        Name = name,
        Role = role,
        AddedAt = now,
        Version = 1,
    };

    public void Remove(DateTimeOffset now)
    {
        RemovedAt = now;
        Version++;
    }
}

internal enum StaffActionType
{
    Added,
    Removed,
}

/// <summary>Append-only log of the owner, saved in the same transaction as the change. A trigger refuses UPDATE, DELETE and TRUNCATE.</summary>
internal sealed class StaffAction
{
    public Guid Id { get; init; }

    public Guid StaffId { get; init; }

    public Guid OwnerId { get; init; }

    public StaffActionType Action { get; init; }

    public DateTimeOffset At { get; init; }
}
