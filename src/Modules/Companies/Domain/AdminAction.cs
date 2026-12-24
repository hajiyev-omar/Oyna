namespace Companies.Domain;

internal enum AdminActionType
{
    ApplicationApproved,
    ApplicationRejected,
}

/// <summary>Append-only log, saved in the same transaction as the change. A trigger refuses UPDATE, DELETE and TRUNCATE.</summary>
internal sealed class AdminAction
{
    public Guid Id { get; init; }

    public Guid AdminId { get; init; }

    public AdminActionType Action { get; init; }

    public Guid ApplicationId { get; init; }

    /// <summary>Only for an approval.</summary>
    public Guid? CompanyId { get; init; }

    /// <summary>Only for a rejection.</summary>
    public string? Reason { get; init; }

    public DateTimeOffset At { get; init; }
}
