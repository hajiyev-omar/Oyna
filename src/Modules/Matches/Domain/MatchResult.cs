namespace Matches.Domain;

/// <summary>B3 of the core document.</summary>
internal enum ResultStatus
{
    AwaitingScores,

    /// <summary>One side has sent a score, the other one has time until <see cref="MatchResult.AnswerUntil"/>.</summary>
    OneSubmitted,

    /// <summary>An admin decides which score is right.</summary>
    Disputed,

    /// <summary>The result is known; the rating waits for disputes and late entries.</summary>
    Accepted,

    /// <summary>Nothing changes any more, <c>MatchResultFinalizedV1</c> is sent.</summary>
    Final,
}

internal enum ResultSource
{
    Agreed,

    /// <summary>The second captain was silent.</summary>
    Timeout,
    Admin,
    NoResult,
}

/// <param name="A">Of side A, the side of the captain of the match.</param>
internal readonly record struct Score(int A, int B)
{
    public const int Max = 99;
}

/// <summary>matches.results, one per match that was played. Changed only through <see cref="ResultSheet"/>.</summary>
internal sealed class MatchResult
{
    private MatchResult()
    {
    }

    public Guid MatchId { get; private set; }

    public ResultStatus Status { get; private set; }

    /// <summary>Only for <see cref="ResultStatus.Accepted"/> and <see cref="ResultStatus.Final"/>.</summary>
    public ResultSource? Source { get; private set; }

    public int? ScoreA { get; private set; }

    public int? ScoreB { get; private set; }

    /// <summary>Without any score until then there is no result.</summary>
    public DateTimeOffset NoResultAt { get; private set; }

    public DateTimeOffset? AnswerUntil { get; private set; }

    /// <summary>Until then a player can dispute the accepted score. Null when nobody can.</summary>
    public DateTimeOffset? DisputeUntil { get; private set; }

    public DateTimeOffset? RatingAt { get; private set; }

    public DateTimeOffset? FinalizedAt { get; private set; }

    public Score? Score => ScoreA is { } a && ScoreB is { } b ? new Score(a, b) : null;

    public static MatchResult Of(Match match) => new()
    {
        MatchId = match.Id,
        Status = ResultStatus.AwaitingScores,
        NoResultAt = match.EndsAt.AddHours(match.NoResultHours),
    };

    public void WaitForSecond(DateTimeOffset until) => (Status, AnswerUntil) = (ResultStatus.OneSubmitted, until);

    public void Accept(ResultSource source, Score? score, DateTimeOffset? disputeUntil, DateTimeOffset ratingAt)
    {
        (Status, Source, ScoreA, ScoreB) = (ResultStatus.Accepted, source, score?.A, score?.B);
        (DisputeUntil, RatingAt) = (disputeUntil, ratingAt);
    }

    public void Dispute()
    {
        (Status, Source, ScoreA, ScoreB) = (ResultStatus.Disputed, null, null, null);
        (DisputeUntil, RatingAt) = (null, null);
    }

    public void Close(DateTimeOffset now) => (Status, FinalizedAt) = (ResultStatus.Final, now);
}

/// <summary>The score a side has sent. One per side, never changed.</summary>
internal sealed class ScoreReport
{
    public Guid MatchId { get; init; }

    public Side Side { get; init; }

    public Guid PlayerId { get; init; }

    public int ScoreA { get; init; }

    public int ScoreB { get; init; }

    public DateTimeOffset SentAt { get; init; }

    public Score Score => new(ScoreA, ScoreB);
}
