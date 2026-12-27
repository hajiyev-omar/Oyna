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

    /// <summary>Only for a cancellation and a rejection.</summary>
    public string? Reason { get; init; }

    /// <summary>What changed: "startsOn: 2027-01-10 → 2027-01-17", a line per field.</summary>
    public string? Details { get; init; }

    public DateTimeOffset At { get; init; }
}
