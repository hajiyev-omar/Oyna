namespace Identity.Domain;

internal enum AdminActionType
{
    Blocked,
    Unblocked,
    Warned,
    WarningCleared,
    PhoneChanged,
    LoginLockCleared,
    RoleGranted,
    RoleRevoked,
}

/// <summary>
/// One line of the append-only log, saved in the same transaction as the change it describes. A trigger refuses
/// UPDATE, DELETE and TRUNCATE.
/// </summary>
internal sealed class AdminAction
{
    public Guid Id { get; init; }

    /// <summary>Null: the platform itself, only for Blocked.</summary>
    public Guid? AdminId { get; init; }

    public Guid UserId { get; init; }

    public AdminActionType Action { get; init; }

    public string Reason { get; init; } = null!;

    public DateTimeOffset At { get; init; }

    /// <summary>Only for RoleGranted and RoleRevoked.</summary>
    public string? Role { get; init; }

    /// <summary>Only for Blocked; null there means permanent.</summary>
    public DateTimeOffset? BlockedUntil { get; init; }
}

/// <summary>A number the user had before. The current one is in <see cref="User.Phone"/>.</summary>
internal sealed class PhoneChange
{
    public Guid Id { get; init; }

    public Guid UserId { get; init; }

    public string OldPhone { get; init; } = null!;

    public string NewPhone { get; init; } = null!;

    public DateTimeOffset ChangedAt { get; init; }
}
