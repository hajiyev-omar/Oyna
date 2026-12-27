using Access.Contracts;
using SharedKernel;

namespace Matches.Domain;

/// <summary>A moment at which the result has to be looked at again.</summary>
internal enum ResultDeadline
{
    /// <summary>Nobody has sent a score: no result.</summary>
    NoResult,

    /// <summary>The second captain is silent: the first score stands.</summary>
    ScoreTimeout,

    /// <summary>Nobody can change the result any more: the rating.</summary>
    ResultFinal,
}

/// <summary>
/// The result of a match with everything it depends on, read under the lock of the match row. Every rule about scores and
/// disputes is here. <see cref="Deadlines"/> and <see cref="IsFinalizedNow"/> tell what has to be sent with the change.
/// </summary>
internal sealed class ResultSheet(
    Lobby lobby,
    MatchResult result,
    IReadOnlyCollection<ScoreReport> reports,
    IReadOnlyCollection<Dispute> disputes,
    MatchAttendance attendance,
    MatchesOptions options)
{
    private readonly List<ScoreReport> _reports = [.. reports];
    private readonly List<Dispute> _disputes = [.. disputes];
    private readonly List<(ResultDeadline Deadline, DateTimeOffset At)> _deadlines = [];

    public Lobby Lobby { get; } = lobby;

    public Match Match => Lobby.Match;

    public MatchResult Result { get; } = result;

    public MatchAttendance Attendance { get; } = attendance;

    public IReadOnlyList<ScoreReport> Reports => _reports;

    public IReadOnlyList<Dispute> Disputes => _disputes;

    /// <summary>What this change has started to wait for.</summary>
    public IReadOnlyList<(ResultDeadline Deadline, DateTimeOffset At)> Deadlines => _deadlines;

    public bool IsFinalizedNow { get; private set; }

    public bool HasEntered(Guid playerId) => Attendance.Entries.Any(e => e.PlayerId == playerId);

    public Side? SideOf(Guid playerId) => Lobby.Find(playerId)?.Side;

    public Guid? CaptainOf(Side side) => side == Side.A ? Match.CaptainId : Match.SideBCaptainId;

    public ScoreReport? ReportOf(Side side) => _reports.SingleOrDefault(r => r.Side == side);

    /// <summary>
    /// Who sends the score of a side: its captain, or, if they did not enter, the player who joined the match first among those
    /// who did. Null when nobody has. Asked anew every time: entries made without internet come later.
    /// </summary>
    public Guid? ScorerOf(Side side)
    {
        var entered = Lobby.Taken.Where(s => s.Side == side && HasEntered(s.PlayerId)).ToList();
        return entered.Find(s => s.PlayerId == CaptainOf(side))?.PlayerId
               ?? entered.OrderBy(s => s.CreatedAt).ThenBy(s => s.SeatNo).FirstOrDefault()?.PlayerId;
    }

    /// <summary>Null when the match was played to its end.</summary>
    public static Error? CheckOver(Match match, DateTimeOffset now) => match.StatusAt(now) switch
    {
        MatchStatus.Cancelled => MatchesErrors.NotActive,
        MatchStatus.Active => MatchesErrors.NotOver,
        _ => null,
    };

    public Error? CheckScore(Guid playerId, DateTimeOffset now) =>
        CheckOver(Match, now) is { } notOver ? notOver
        : Lobby.Find(playerId) is not { } seat ? MatchesErrors.MatchNotFound
        : seat.Side is not { } side ? MatchesErrors.NoSides
        : ReportOf(side) is not null ? MatchesErrors.ScoreAlreadySent
        : Attendance.Entries.Count == 0 ? MatchesErrors.NobodyEntered
        : ScorerOf(side) != playerId ? MatchesErrors.NotScorer
        : Result.Status switch
        {
            ResultStatus.AwaitingScores => now < Result.NoResultAt,
            ResultStatus.OneSubmitted => now < Result.AnswerUntil,
            _ => false,
        } ? null : MatchesErrors.ScoreClosed;

    /// <summary>The same scores are accepted, different ones open a dispute.</summary>
    public Result SendScore(Guid playerId, Score score, DateTimeOffset now)
    {
        if (_reports.Any(r => r.PlayerId == playerId && r.Score == score))
        {
            return SharedKernel.Result.Success();   // a repeat
        }

        if (CheckScore(playerId, now) is { } refused)
        {
            return refused;
        }

        var report = new ScoreReport
        {
            MatchId = Match.Id, Side = SideOf(playerId)!.Value, PlayerId = playerId, ScoreA = score.A, ScoreB = score.B, SentAt = now,
        };
        _reports.Add(report);
        if (_reports.Count == 1)
        {
            Result.WaitForSecond(now.AddHours(Match.SecondCaptainHours));
            Wait(ResultDeadline.ScoreTimeout, Result.AnswerUntil!.Value);
            return SharedKernel.Result.Success();
        }

        var (a, b) = (ReportOf(Side.A)!, ReportOf(Side.B)!);
        if (a.Score == b.Score)
        {
            Accept(ResultSource.Agreed, score, now);
        }
        else
        {
            Result.Dispute();
            _disputes.Add(Dispute.AboutScore(Match.Id, playerId, a.PlayerId, a.Score, b.PlayerId, b.Score, now, options.DisputeDue));
        }

        return SharedKernel.Result.Success();
    }

    /// <summary>A deadline has come. An early, repeated or late run changes nothing: the state decides, not the message.</summary>
    public void Pass(ResultDeadline deadline, DateTimeOffset now)
    {
        switch (deadline)
        {
            case ResultDeadline.NoResult when Result.Status == ResultStatus.AwaitingScores && now >= Result.NoResultAt:
                Accept(ResultSource.NoResult, score: null, now);
                break;
            case ResultDeadline.ScoreTimeout when Result.Status == ResultStatus.OneSubmitted && now >= Result.AnswerUntil:
                Accept(ResultSource.Timeout, _reports.Single().Score, now);
                break;
            case ResultDeadline.ResultFinal:
                TryFinalize(now);
                break;
        }
    }

    public void Wait(ResultDeadline deadline, DateTimeOffset at) => _deadlines.Add((deadline, at));

    /// <summary>
    /// Only what captains said can be disputed. The rating never comes before the late entries, whoever decides.
    /// </summary>
    private void Accept(ResultSource source, Score? score, DateTimeOffset now)
    {
        DateTimeOffset? disputeUntil = source is ResultSource.Agreed or ResultSource.Timeout ? now + options.DisputeWindow : null;
        var entriesAt = Match.EndsAt + options.OfflineEntryWait;
        Result.Accept(source, score, disputeUntil, disputeUntil > entriesAt ? disputeUntil.Value : entriesAt);
        if (Result.RatingAt > now)
        {
            Wait(ResultDeadline.ResultFinal, Result.RatingAt.Value);
        }

        TryFinalize(now);
    }

    private void TryFinalize(DateTimeOffset now)
    {
        if (Result.Status == ResultStatus.Accepted && now >= Result.RatingAt && !_disputes.Exists(d => d.IsOpen))
        {
            Result.Close(now);
            IsFinalizedNow = true;
        }
    }
}
