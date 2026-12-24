namespace Teams.Domain;

internal enum RatingChangeKind
{
    Start,
    Match,
}

internal enum MatchResult
{
    Win,
    Draw,
    Loss,
}

/// <summary>One line of the append-only rating log. A trigger refuses UPDATE, DELETE and TRUNCATE.</summary>
internal sealed class RatingChange
{
    /// <summary>Assigned by the database, in the order of the changes.</summary>
    public long Id { get; init; }

    public Guid TeamId { get; init; }

    public RatingChangeKind Kind { get; init; }

    /// <summary>Null only for the start. Unique per team: a repeated event cannot count a match twice.</summary>
    public Guid? MatchId { get; init; }

    public MatchResult? Result { get; init; }

    public int Delta { get; init; }

    public int RatingAfter { get; init; }

    public short? KFactor { get; init; }

    public DateTimeOffset At { get; init; }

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
}
