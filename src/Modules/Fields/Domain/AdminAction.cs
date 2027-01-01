namespace Fields.Domain;

internal enum AdminActionType
{
    ApplicationApproved,
    ApplicationRejected,
    ComplexHidden,
    ComplexShown,
    ChangeApproved,
    ChangeRejected,
}

/// <summary>Append-only log, saved in the same transaction as the change. A trigger refuses UPDATE, DELETE and TRUNCATE.</summary>
internal sealed class AdminAction
{
    public Guid Id { get; init; }

    public Guid AdminId { get; init; }

    public AdminActionType Action { get; init; }

    /// <summary>For the two application actions.</summary>
    public Guid? ApplicationId { get; init; }

    /// <summary>Everything except a rejection.</summary>
    public Guid? ComplexId { get; init; }

    /// <summary>For the two decisions about a change of a complex.</summary>
    public Guid? ChangeId { get; init; }

    /// <summary>Everything except an approval.</summary>
    public string? Reason { get; init; }

    public DateTimeOffset? HiddenUntil { get; init; }

    public DateTimeOffset At { get; init; }
}
