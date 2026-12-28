namespace Matches.Domain;

internal enum SeatStatus
{
    Taken,
    Left,
    Removed,

    /// <summary>The player was blocked, and the match starts before the block ends.</summary>
    Blocked,

    /// <summary>The match was cancelled while the player was in it.</summary>
    Released,
}

/// <summary>How the player got the seat.</summary>
internal enum SeatSource
{
    Captain,
    Join,
    Request,
    Invite,

    /// <summary>The captain gave it to a friend without asking.</summary>
    WrittenIn,
}

internal enum Side
{
    A,
    B,
}

/// <summary>One stay of a player in a match. Coming back is a new seat.</summary>
internal sealed class Seat
{
    private Seat()
    {
    }

    public Seat(Match match, int seatNo, Guid playerId, SeatSource source, bool wasNew, DateTimeOffset now)
    {
        Id = Guid.NewGuid();
        MatchId = match.Id;
        MatchCapacity = match.Capacity;
        SeatNo = seatNo;
        PlayerId = playerId;
        Source = source;
        WasNew = wasNew;
        CreatedAt = now;
    }

    public Guid Id { get; private set; }

    public Guid MatchId { get; private set; }

    /// <summary>A copy for ck_seat_no; the composite foreign key keeps it equal to the match.</summary>
    public int MatchCapacity { get; private set; }

    public int SeatNo { get; private set; }

    public Guid PlayerId { get; private set; }

    public SeatStatus Status { get; private set; }

    public SeatSource Source { get; private set; }

    /// <summary>"Yeni" at the moment of joining: at most two of them come through the open list.</summary>
    public bool WasNew { get; private set; }

    public Side? Side { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    /// <summary>Left after the free time. Costs rating when nobody takes the place, see <see cref="Lobby.LateLeavers"/>.</summary>
    public bool IsLate { get; private set; }

    /// <summary>For a late leave: who took the place again.</summary>
    public Guid? ReplacedBySeatId { get; set; }

    public bool IsTaken => Status == SeatStatus.Taken;

    public void End(SeatStatus status, DateTimeOffset now, bool isLate = false)
    {
        Status = status;
        EndedAt = now;
        IsLate = isLate;
    }
}

internal enum JoinKind
{
    /// <summary>The player asked; the captain answers.</summary>
    Request,

    /// <summary>The captain asked this player by name.</summary>
    Invitation,
}

/// <summary>An open request or a personal invitation, one per match and player. An answer deletes it.</summary>
internal sealed class OpenJoin
{
    public Guid MatchId { get; init; }

    public Guid PlayerId { get; init; }

    public JoinKind Kind { get; set; }

    /// <summary>A request that was open when the match became full (M-21c). The player can ask again.</summary>
    public bool IsClosed { get; set; }

    /// <summary>The player for a request, the captain for an invitation.</summary>
    public Guid CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
