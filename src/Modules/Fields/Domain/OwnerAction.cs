namespace Fields.Domain;

internal enum OwnerActionType
{
    HoursChanged,
    AmenitiesChanged,
    ChangeSent,
    ChangeWithdrawn,
    FieldAdded,
    FieldChanged,
    FieldSwitchedOff,
    FieldSwitchedOn,
}

/// <summary>
/// Append-only log of what the owner did with complexes and fields, without the prices (<see cref="PriceChange"/>). The lines of hours and
/// switches are also the history that the numbers of past days are counted with. A trigger refuses UPDATE, DELETE and TRUNCATE.
/// </summary>
internal sealed class OwnerAction
{
    public Guid Id { get; init; }

    /// <summary>The order. Lines of one complex are written under its lock.</summary>
    public long Number { get; init; }

    public Guid OwnerId { get; init; }

    public OwnerActionType Action { get; init; }

    public Guid ComplexId { get; init; }

    /// <summary>For the actions with a field.</summary>
    public Guid? FieldId { get; init; }

    /// <summary>For the two actions with a change.</summary>
    public Guid? ChangeId { get; init; }

    /// <summary>JSON. Null where there was nothing, and for a switch and a change: they say it themselves.</summary>
    public string? Before { get; init; }

    public string? After { get; init; }

    public DateTimeOffset At { get; init; }
}
