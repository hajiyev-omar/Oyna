namespace Access.Domain;

internal enum CheckInMethod
{
    Qr,
    Manual,
}

internal enum CheckInStatus
{
    /// <summary>The code was right. The player is not in yet.</summary>
    Scanned,
    Confirmed,
    Rejected,
}

internal enum ManualReason
{
    PhoneOff,
    NoPhone,
    CodeNotRead,
    Other,
}

/// <summary>One decision at the gate. A player has at most one confirmed entry per booking; every later one is a repeat.</summary>
internal sealed class CheckIn
{
    public const int MinComment = 5;
    public const int MaxComment = 300;

    public Guid Id { get; init; }

    public Guid MatchId { get; init; }

    public Guid BookingId { get; init; }

    public Guid ComplexId { get; init; }

    public Guid FieldId { get; init; }

    public Guid PlayerId { get; init; }

    /// <summary>Only for <see cref="CheckInMethod.Qr"/>.</summary>
    public Guid? TicketId { get; init; }

    public CheckInMethod Method { get; init; }

    public CheckInStatus Status { get; private set; }

    /// <summary>The player had entered before: a line in the log, not a second entry.</summary>
    public bool IsRepeat { get; set; }

    public bool IsOffline { get; init; }

    public ManualReason? ManualReason { get; init; }

    public string? Comment { get; init; }

    public Guid StaffId { get; init; }

    public DateTimeOffset ScannedAt { get; init; }

    public DateTimeOffset? DecidedAt { get; private set; }

    public void Confirm(DateTimeOffset now) => Decide(CheckInStatus.Confirmed, now);

    public void Reject(DateTimeOffset now) => Decide(CheckInStatus.Rejected, now);

    private void Decide(CheckInStatus status, DateTimeOffset now)
    {
        Status = status;
        DecidedAt = now;
    }
}
