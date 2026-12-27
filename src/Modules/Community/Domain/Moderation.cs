namespace Community.Domain;

internal enum ComplaintReason
{
    Insult,
    Advertising,
    FalseReview,
    Other,
}

internal enum ComplaintDecision
{
    Rejected,
    Hidden,
}

/// <summary>One per player and message, for ever.</summary>
internal sealed class Complaint
{
    public Guid MessageId { get; init; }

    public Guid PlayerId { get; init; }

    public ComplaintReason Reason { get; init; }

    public string? Comment { get; init; }

    public DateTimeOffset At { get; init; }

    /// <summary>Null while it is open. One decision closes all open complaints of a message.</summary>
    public ComplaintDecision? Decision { get; private set; }

    /// <summary>For a hidden message the same moment as <see cref="Message.HiddenAt"/>.</summary>
    public DateTimeOffset? DecidedAt { get; private set; }

    public void Decide(ComplaintDecision decision, DateTimeOffset now) => (Decision, DecidedAt) = (decision, now);
}

/// <summary>Stops topics and replies, nothing else. A ban that was lifted has no row; the log keeps both.</summary>
internal sealed class WritingBan
{
    public static readonly TimeSpan Length = TimeSpan.FromDays(14);

    public Guid PlayerId { get; init; }

    public DateTimeOffset Until { get; private set; }

    /// <summary>A longer ban is never made shorter.</summary>
    public void Extend(DateTimeOffset now) => Until = Until > now + Length ? Until : now + Length;
}

internal enum AdminActionType
{
    ComplaintsRejected,
    MessageHidden,
    MessageShown,
    WritingBanned,
    WritingBanLifted,
    TopicPinned,
    TopicUnpinned,
}

/// <summary>
/// Append-only log, saved in the same transaction as the change. A trigger refuses UPDATE, DELETE and TRUNCATE. Undoing a decision is a new
/// line, the old one stays.
/// </summary>
internal sealed class AdminAction
{
    public Guid Id { get; init; }

    public Guid AdminId { get; init; }

    public AdminActionType Action { get; init; }

    /// <summary>A topic has the id of its first message. Null only for a lifted ban.</summary>
    public Guid? MessageId { get; init; }

    /// <summary>The author of the message or who has the ban. Null for an official topic.</summary>
    public Guid? PlayerId { get; init; }

    /// <summary>Only for the two actions that undo something: A-14 asks for none.</summary>
    public string? Reason { get; init; }

    /// <summary>What was decided: "Insult 3, Other 1", or the end of the ban.</summary>
    public string? Details { get; init; }

    public DateTimeOffset At { get; init; }
}
