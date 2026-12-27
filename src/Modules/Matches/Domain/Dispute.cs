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

    private static Score? ToScore(int? a, int? b) => a is { } x && b is { } y ? new Score(x, y) : null;
}
