namespace Championships.Domain;

/// <summary>In the order of A-13.</summary>
internal enum ApplicationStatus
{
    Approved,
    Waiting,
    Rejected,
    Withdrawn,
}

/// <summary>
/// A team that wants to take part. An approved one is the participant: games, scores and goals will point to it and to the players
/// of its squad.
/// </summary>
internal sealed class Application
{
    private Application()
    {
    }

    public Guid Id { get; private set; }

    public Guid ChampionshipId { get; private set; }

    /// <summary>
    /// Copy of <see cref="Championship.Places"/>, tied to it by a foreign key: a CHECK can only compare columns of one row.
    /// </summary>
    public int ChampionshipPlaces { get; private set; }

    public Guid TeamId { get; private set; }

    public Guid CaptainId { get; private set; }

    public DateTimeOffset AppliedAt { get; private set; }

    public ApplicationStatus Status { get; private set; }

    /// <summary>1 to the number of places and unique among the approved ones: the database cannot hold one team too many.</summary>
    public int? Place { get; private set; }

    public Guid? DecidedBy { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    public string? RejectReason { get; private set; }

    /// <summary>1 is the strongest. Set together with the groups, as everything below.</summary>
    public int? DrawOrder { get; private set; }

    /// <summary>1 is A. Null in a play-off.</summary>
    public int? GroupNo { get; private set; }

    /// <summary>The rating the groups were formed with. Null when the team was new.</summary>
    public int? DrawRating { get; private set; }

    public List<SquadPlayer> Squad { get; private set; } = [];

    public bool IsActive => Status is ApplicationStatus.Waiting or ApplicationStatus.Approved;

    public static Application Create(
        Guid id, Championship championship, Guid teamId, Guid captainId, IEnumerable<Guid> playerIds, DateTimeOffset now) => new()
    {
        Id = id,
        ChampionshipId = championship.Id,
        ChampionshipPlaces = championship.Places!.Value,
        TeamId = teamId,
        CaptainId = captainId,
        AppliedAt = now,
        Status = ApplicationStatus.Waiting,
        Squad = [.. playerIds.Select(p => new SquadPlayer(id, championship.Id, p))],
    };

    public void Approve(Guid adminId, int place, DateTimeOffset now)
    {
        (Status, Place) = (ApplicationStatus.Approved, place);
        (DecidedBy, DecidedAt) = (adminId, now);
    }

    public void Reject(Guid adminId, string reason, DateTimeOffset now)
    {
        End(ApplicationStatus.Rejected);
        (DecidedBy, DecidedAt, RejectReason) = (adminId, now, reason);
    }

    public void Withdraw() => End(ApplicationStatus.Withdrawn);

    public void SetDraw(DrawnTeam drawn, int? rating) =>
        (DrawOrder, GroupNo, DrawRating) = (drawn.Order, drawn.GroupNo, rating);

    private void End(ApplicationStatus status)
    {
        (Status, Place) = (status, null);
        Squad.ForEach(p => p.Release());
    }
}

/// <summary>One player in one squad per championship, until the application is rejected or withdrawn.</summary>
internal sealed class SquadPlayer
{
    private SquadPlayer()
    {
    }

    public SquadPlayer(Guid applicationId, Guid championshipId, Guid playerId) =>
        (ApplicationId, ChampionshipId, PlayerId) = (applicationId, championshipId, playerId);

    public Guid ApplicationId { get; private set; }

    /// <summary>Copy for the unique index, tied to the application by a foreign key.</summary>
    public Guid ChampionshipId { get; private set; }

    public Guid PlayerId { get; private set; }

    public bool IsReleased { get; private set; }

    public void Release() => IsReleased = true;
}
