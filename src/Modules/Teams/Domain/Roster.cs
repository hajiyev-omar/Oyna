using SharedKernel;

namespace Teams.Domain;

/// <summary>In the order of the lists: the captain first.</summary>
internal enum TeamRole
{
    Captain,
    Deputy,
    Player,
}

internal sealed class Member
{
    private Member()
    {
    }

    public Member(Guid teamId, Guid playerId, int place, TeamRole role, DateTimeOffset joinedAt)
    {
        TeamId = teamId;
        PlayerId = playerId;
        Place = (short)place;
        Role = role;
        JoinedAt = joinedAt;
    }

    public Guid TeamId { get; private set; }

    public Guid PlayerId { get; private set; }

    /// <summary>1 to 16 and unique in the team: the database cannot hold a 17th member.</summary>
    public short Place { get; private set; }

    public TeamRole Role { get; set; }

    public DateTimeOffset JoinedAt { get; private set; }
}

internal enum JoinKind
{
    /// <summary>The player asked; the captain or a deputy answers.</summary>
    Request,

    /// <summary>The team asked; the player answers.</summary>
    Invitation,
}

/// <summary>An open request or invitation, one per team and player. Any answer deletes it.</summary>
internal sealed class OpenJoin
{
    public Guid TeamId { get; init; }

    public Guid PlayerId { get; init; }

    public JoinKind Kind { get; init; }

    /// <summary>The player for a request, the captain or deputy for an invitation.</summary>
    public Guid CreatedBy { get; init; }

    public DateTimeOffset CreatedAt { get; init; }
}

/// <summary>A team and its members, read under the lock of the team row.</summary>
internal sealed class Roster(Team team, IReadOnlyCollection<Member> members)
{
    /// <summary>"12 / 16" of M-32. Also ck_place in the database.</summary>
    public const int MaxMembers = 16;

    public Team Team { get; } = team;

    public bool IsFull => members.Count >= MaxMembers;

    public Member? Find(Guid playerId) => members.SingleOrDefault(m => m.PlayerId == playerId);

    public bool IsCaptain(Guid playerId) => Find(playerId)?.Role == TeamRole.Captain;

    /// <summary>The captain and deputies invite and answer requests.</summary>
    public bool CanManage(Guid playerId) => Find(playerId)?.Role is TeamRole.Captain or TeamRole.Deputy;

    /// <summary>The new member with the lowest free place; save it.</summary>
    public Result<Member> Add(Guid playerId, DateTimeOffset now)
    {
        if (IsFull)
        {
            return TeamsErrors.TeamFull;
        }

        var place = Enumerable.Range(1, MaxMembers).First(p => members.All(m => m.Place != p));
        return new Member(Team.Id, playerId, place, TeamRole.Player, now);
    }

    /// <summary>The member to delete, or null when the player is not in the team.</summary>
    public Result<Member?> Remove(Guid actorId, Guid playerId)
    {
        if (!CanManage(actorId))
        {
            return TeamsErrors.NotAllowed;
        }

        var member = Find(playerId);
        if (member is not null && member.Role != TeamRole.Player && !IsCaptain(actorId))
        {
            return TeamsErrors.NotAllowed;
        }

        return member?.Role == TeamRole.Captain ? TeamsErrors.IsCaptain : Result.Success(member);
    }
}
