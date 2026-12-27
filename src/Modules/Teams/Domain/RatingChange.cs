namespace Teams.Domain;

internal enum RatingChangeKind
{
    Start,

    /// <summary>The first score of a match that counts.</summary>
    Match,

    /// <summary>Everything after it, and a result that does not count.</summary>
    Correction,
}

internal enum MatchResult
{
    Win,
    Draw,
    Loss,
}

/// <summary>What a game is counted from, also when its score is corrected later.</summary>
internal sealed record GameSnapshot(int Rating, Guid OpponentId, int OpponentRating, int KFactor);

/// <summary>One line of the append-only rating log. A trigger refuses UPDATE, DELETE and TRUNCATE.</summary>
internal sealed class RatingChange
{
    /// <summary>Assigned by the database, in the order of the changes.</summary>
    public long Id { get; init; }

    public Guid TeamId { get; init; }

    public RatingChangeKind Kind { get; init; }

    /// <summary>A match or a game of a championship. Null only for the start.</summary>
    public Guid? MatchId { get; init; }

    /// <summary>Unique per team and match: a repeated event cannot count twice. The last one is the result of the match.</summary>
    public int ResultNo { get; init; }

    /// <summary>Null for the start and when the result does not count.</summary>
    public MatchResult? Result { get; init; }

    /// <summary>With <see cref="OpponentId"/> and <see cref="OpponentRating"/> only for a game that counts.</summary>
    public int? RatingBefore { get; init; }

    public Guid? OpponentId { get; init; }

    public int? OpponentRating { get; init; }

    public int Delta { get; init; }

    public int RatingAfter { get; init; }

    public short? KFactor { get; init; }

    public DateTimeOffset At { get; init; }

    public GameSnapshot? Snapshot => RatingBefore is null
        ? null
        : new GameSnapshot(RatingBefore.Value, OpponentId!.Value, OpponentRating!.Value, KFactor!.Value);

    public static RatingChange Start(Team team, DateTimeOffset now) =>
        new() { TeamId = team.Id, Kind = RatingChangeKind.Start, RatingAfter = team.Rating, At = now };

    public static RatingChange Match(Team team, Guid matchId, MatchResult result, int delta, int kFactor, DateTimeOffset now) => new()
    {
        TeamId = team.Id,
        Kind = RatingChangeKind.Match,
        MatchId = matchId,
        Result = result,
        Delta = delta,
        RatingAfter = team.Rating,
        KFactor = (short)kFactor,
        At = now,
    };

    public static RatingChange Game(
        Team team, GameOutcome game, MatchResult? result, int delta, GameSnapshot? snapshot, bool isFirst, DateTimeOffset now) => new()
    {
        TeamId = team.Id,
        Kind = isFirst && result is not null ? RatingChangeKind.Match : RatingChangeKind.Correction,
        MatchId = game.GameId,
        ResultNo = game.ResultNo,
        Result = result,
        Delta = delta,
        RatingAfter = team.Rating,
        RatingBefore = snapshot?.Rating,
        OpponentId = snapshot?.OpponentId,
        OpponentRating = snapshot?.OpponentRating,
        KFactor = (short?)snapshot?.KFactor,
        At = now,
    };
}
