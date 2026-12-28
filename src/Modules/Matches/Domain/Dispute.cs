namespace Matches.Domain;

internal enum DisputeKind
{
    Score,

    /// <summary>"Bu o deyildi": somebody else entered with the ticket of this player.</summary>
    Person,
}

internal enum DisputeDecision
{
    ScoreA,
    ScoreB,

    /// <summary>It was the player; the result stays.</summary>
    Rejected,
    NoResult,
}

/// <summary>
/// matches.disputes. The first party is side A or, for <see cref="DisputeKind.Person"/>, who opened it; the second one is
/// side B or the player it is about.
/// </summary>
internal sealed class Dispute
{
    private Dispute()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>"D-311", assigned by the database.</summary>
    public long Number { get; private set; }

    public Guid MatchId { get; private set; }

    public DisputeKind Kind { get; private set; }

    public Guid OpenedBy { get; private set; }

    public DateTimeOffset OpenedAt { get; private set; }

    /// <summary>When the moderator promises an answer. Nothing happens by itself.</summary>
    public DateTimeOffset DueAt { get; private set; }

    /// <summary>Null when nobody of side A has entered.</summary>
    public Guid? FirstPlayerId { get; private set; }

    public int? FirstScoreA { get; private set; }

    public int? FirstScoreB { get; private set; }

    public string? FirstText { get; private set; }

    /// <summary>Null when nobody of side B has entered.</summary>
    public Guid? SecondPlayerId { get; private set; }

    public int? SecondScoreA { get; private set; }

    public int? SecondScoreB { get; private set; }

    public string? SecondText { get; private set; }

    public DateTimeOffset? AskedAt { get; private set; }

    public DisputeDecision? Decision { get; private set; }

    public Guid? DecidedBy { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    public string? Reason { get; private set; }

    public bool IsOpen => Decision is null;

    public Score? FirstScore => ToScore(FirstScoreA, FirstScoreB);

    public Score? SecondScore => ToScore(SecondScoreA, SecondScoreB);

    /// <param name="playerA">Null when nobody of side A has entered; the same for B.</param>
    public static Dispute AboutScore(
        Guid matchId, Guid openedBy, Guid? playerA, Score scoreA, Guid? playerB, Score scoreB, DateTimeOffset now, TimeSpan due) => new()
    {
        Id = Guid.NewGuid(),
        MatchId = matchId,
        Kind = DisputeKind.Score,
        OpenedBy = openedBy,
        OpenedAt = now,
        DueAt = now + due,
        FirstPlayerId = playerA,
        FirstScoreA = scoreA.A,
        FirstScoreB = scoreA.B,
        SecondPlayerId = playerB,
        SecondScoreA = scoreB.A,
        SecondScoreB = scoreB.B,
    };

    public static Dispute AboutPerson(
        Guid matchId, Guid openedBy, Guid playerId, string text, DateTimeOffset now, TimeSpan due) => new()
    {
        Id = Guid.NewGuid(),
        MatchId = matchId,
        Kind = DisputeKind.Person,
        OpenedBy = openedBy,
        OpenedAt = now,
        DueAt = now + due,
        FirstPlayerId = openedBy,
        FirstText = text,
        SecondPlayerId = playerId,
    };

    public bool IsParty(Guid playerId) => FirstPlayerId == playerId || SecondPlayerId == playerId;

    /// <param name="playerId">A party, here and below.</param>
    public string? TextOf(Guid playerId) => FirstPlayerId == playerId ? FirstText : SecondText;

    public Score? ScoreOf(Guid playerId) => FirstPlayerId == playerId ? FirstScore : SecondScore;

    /// <summary>The other party of this one.</summary>
    public (Guid? PlayerId, Score? Score) Against(Guid playerId) =>
        FirstPlayerId == playerId ? (SecondPlayerId, SecondScore) : (FirstPlayerId, FirstScore);

    public void Write(Guid playerId, string text)
    {
        if (FirstPlayerId == playerId)
        {
            FirstText = text;
        }
        else
        {
            SecondText = text;
        }
    }

    public void Ask(DateTimeOffset now) => AskedAt ??= now;

    public bool Allows(DisputeDecision decision) => decision switch
    {
        DisputeDecision.NoResult => true,
        DisputeDecision.Rejected => Kind == DisputeKind.Person,
        _ => Kind == DisputeKind.Score,
    };

    public bool Allows(DisputeAnswerValue answer) => answer switch
    {
        DisputeAnswerValue.DontKnow => true,
        DisputeAnswerValue.SamePerson or DisputeAnswerValue.OtherPerson => Kind == DisputeKind.Person,
        _ => Kind == DisputeKind.Score,
    };

    public void Decide(DisputeDecision decision, Guid adminId, string reason, DateTimeOffset now) =>
        (Decision, DecidedBy, Reason, DecidedAt) = (decision, adminId, reason, now);

    private static Score? ToScore(int? a, int? b) => a is { } x && b is { } y ? new Score(x, y) : null;
}

internal enum DisputeAnswerValue
{
    ScoreA,
    ScoreB,
    SamePerson,
    OtherPerson,
    DontKnow,
}

/// <summary>What a player said when the moderator asked. One per player, never changed.</summary>
internal sealed class DisputeAnswer
{
    public Guid DisputeId { get; init; }

    public Guid PlayerId { get; init; }

    public DisputeAnswerValue Answer { get; init; }

    public DateTimeOffset AnsweredAt { get; init; }
}

/// <summary>A photo or a video in the statement of a party. Only its author and admins can open it.</summary>
internal sealed class DisputeFile
{
    public const int MaxPhotoBytes = 10 * 1024 * 1024;
    public const int MaxVideoBytes = 50 * 1024 * 1024;
    public const int MaxPhotos = 3;
    public const int MaxVideos = 1;

    public Guid Id { get; init; }

    public Guid DisputeId { get; init; }

    public Guid PlayerId { get; init; }

    /// <summary>Key in the storage, never leaves the server.</summary>
    public string StorageKey { get; init; } = null!;

    public string ContentType { get; init; } = null!;

    public long SizeBytes { get; init; }

    public DateTimeOffset UploadedAt { get; init; }
}

internal enum AdminActionType
{
    DisputeAsked,
    DisputeDecided,
}

/// <summary>Append-only log, saved in the same transaction as the change. A trigger refuses UPDATE, DELETE and TRUNCATE.</summary>
internal sealed class AdminAction
{
    public Guid Id { get; init; }

    public Guid AdminId { get; init; }

    public AdminActionType Action { get; init; }

    public Guid DisputeId { get; init; }

    public Guid MatchId { get; init; }

    /// <summary>Only for a decision, as the reason.</summary>
    public DisputeDecision? Decision { get; init; }

    public string? Reason { get; init; }

    public DateTimeOffset At { get; init; }
}
