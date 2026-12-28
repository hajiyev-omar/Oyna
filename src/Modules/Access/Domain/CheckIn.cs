using Matches.Contracts;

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

    /// <summary>From the scan to "Buraxıldı": the face was compared just now.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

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

    /// <summary>Who scanned it, and after the decision who decided.</summary>
    public Guid StaffId { get; private set; }

    public DateTimeOffset ScannedAt { get; init; }

    public DateTimeOffset? DecidedAt { get; private set; }

    public static CheckIn Scan(
        Ticket ticket, Guid staffId, bool isRepeat, DateTimeOffset now, bool isOffline = false) => new()
    {
        Id = Guid.NewGuid(),
        MatchId = ticket.MatchId,
        BookingId = ticket.BookingId,
        ComplexId = ticket.ComplexId,
        FieldId = ticket.FieldId,
        PlayerId = ticket.PlayerId,
        TicketId = ticket.Id,
        Method = CheckInMethod.Qr,
        IsRepeat = isRepeat,
        IsOffline = isOffline,
        StaffId = staffId,
        ScannedAt = now,
    };

    public static CheckIn ByHand(
        MatchRoster match, Guid complexId, Guid playerId, Guid staffId, ManualReason reason, string? comment, bool isRepeat,
        DateTimeOffset now, bool isOffline = false) => new()
    {
        Id = Guid.NewGuid(),
        MatchId = match.MatchId,
        BookingId = match.BookingId,
        ComplexId = complexId,
        FieldId = match.FieldId,
        PlayerId = playerId,
        Method = CheckInMethod.Manual,
        ManualReason = reason,
        Comment = comment,
        IsRepeat = isRepeat,
        IsOffline = isOffline,
        StaffId = staffId,
        ScannedAt = now,
    };

    public bool IsExpiredAt(DateTimeOffset now) => now > ScannedAt + Lifetime;

    public void Confirm(Guid staffId, DateTimeOffset now) => Decide(CheckInStatus.Confirmed, staffId, now);

    public void Reject(Guid staffId, DateTimeOffset now) => Decide(CheckInStatus.Rejected, staffId, now);

    private void Decide(CheckInStatus status, Guid staffId, DateTimeOffset now)
    {
        Status = status;
        StaffId = staffId;
        DecidedAt = now;
    }
}
