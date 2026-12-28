namespace Championships.Domain;

internal enum AdminActionType
{
    DraftCreated,
    DraftDeleted,
    Published,
    Changed,
    RegistrationClosed,
    RegistrationReopened,
    GroupsFormed,
    Finished,
    Cancelled,
    ApplicationApproved,
    ApplicationRejected,
    SlotChanged,
    SlotCleared,
    ResultEntered,
    ResultCorrected,
    ResultRemoved,
}

/// <summary>
/// Append-only log, saved in the same transaction as the change. A trigger refuses UPDATE, DELETE and TRUNCATE. Autosaves of a draft
/// are not here.
/// </summary>
internal sealed class AdminAction
{
    public Guid Id { get; init; }

    public Guid AdminId { get; init; }

    public AdminActionType Action { get; init; }

    /// <summary>Without a foreign key: the line stays when a draft is deleted.</summary>
    public Guid ChampionshipId { get; init; }

    public Guid? ApplicationId { get; init; }

    /// <summary>For everything about a time or a result, and the game that finished the championship.</summary>
    public Guid? GameId { get; init; }

    /// <summary>Only for a cancellation and a rejection.</summary>
    public string? Reason { get; init; }

    /// <summary>What changed, the old and the new value: "startsOn: 2027-01-10 → 2027-01-17" or "game 7: 2:1 → 1:1", a line per field.</summary>
    public string? Details { get; init; }

    public DateTimeOffset At { get; init; }
}
