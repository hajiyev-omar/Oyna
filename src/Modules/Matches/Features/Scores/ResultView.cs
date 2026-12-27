using System.ComponentModel;
using Matches.Domain;
using Players.Contracts;

namespace Matches.Features.Scores;

internal sealed record PersonDto(Guid Id, string Name)
{
    public static PersonDto? Of(Guid? id, IReadOnlyDictionary<Guid, PlayerSummary> players) =>
        id is { } known ? new PersonDto(known, players[known].Name) : null;
}

internal sealed record ScoreDto(int ScoreA, int ScoreB)
{
    public static ScoreDto? Of(Score? score) => score is { } s ? new ScoreDto(s.A, s.B) : null;
}

internal sealed record ResultSideDto(PersonDto? Captain, PersonDto? Scorer, bool HasSent);

internal sealed record ResultSidesDto(ResultSideDto A, ResultSideDto B);

internal sealed record RatingChangeDto(
    [property: Description("Match, LateLeave or NoShow")] string Kind, int? Delta, int? Before, int? After, bool IsNew)
{
    public static RatingChangeDto? Of(MatchRatingChange? change) =>
        change is null ? null : new RatingChangeDto(change.Kind, change.Delta, change.Before, change.After, change.IsNew);
}

internal sealed record MyResultPart(string? Side, bool HasEntered, bool CanSendScore, ScoreDto? SentScore, bool CanDisputeScore, bool CanReportPlayer);

internal sealed record MyDispute(Guid Id, string Kind, bool IsDecided, bool NeedsStatement);

/// <param name="ScoreA">What the answer ScoreA means.</param>
internal sealed record PlayerQuestion(
    Guid DisputeId, string Kind, ScoreDto? ScoreA, ScoreDto? ScoreB, PersonDto? Player, string? Answer);

/// <summary>The result as one of its players sees it (M-26, M-26b). The score of the other side stays a secret until both are here.</summary>
internal sealed record ResultView(
    Guid MatchId,
    [property: Description("AwaitingScores, OneSubmitted, Disputed, Accepted or Final")] string Status,
    [property: Description("Agreed, Timeout, Admin or NoResult")] string? Source,
    ScoreDto? Score,
    ResultSidesDto? Sides,
    int EnteredCount,
    int SeatCount,
    DateTimeOffset NoResultAt,
    DateTimeOffset? AnswerUntil,
    DateTimeOffset? DisputeUntil,
    DateTimeOffset? RatingAt,
    RatingChangeDto? RatingChange,
    MyResultPart Me,
    IReadOnlyList<MyDispute> Disputes,
    IReadOnlyList<PlayerQuestion> Questions,
    DateTimeOffset ServerTime)
{
    /// <param name="userId">Has a place in the match.</param>
    public static async Task<ResultView> LoadAsync(
        ResultSheet sheet, IPlayersQueries players, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var (match, result) = (sheet.Match, sheet.Result);
        var seats = sheet.Lobby.Taken.ToList();
        var summaries = await players.GetSummariesAsync([.. seats.Select(s => s.PlayerId)], cancellationToken);
        var changes = await players.GetRatingChangesAsync(userId, [match.Id], cancellationToken);
        return new ResultView(
            match.Id,
            result.Status.ToString(),
            result.Source?.ToString(),
            ScoreDto.Of(result.Score),
            match.SplitAt is null ? null : new ResultSidesDto(SideOf(Side.A), SideOf(Side.B)),
            seats.Count(s => sheet.HasEntered(s.PlayerId)),
            seats.Count,
            result.NoResultAt,
            result.AnswerUntil,
            result.DisputeUntil,
            result.RatingAt,
            RatingChangeDto.Of(changes.GetValueOrDefault(match.Id)),
            new MyResultPart(
                sheet.SideOf(userId)?.ToString(),
                sheet.HasEntered(userId),
                sheet.CheckScore(userId, now) is null,
                ScoreDto.Of(sheet.Reports.SingleOrDefault(r => r.PlayerId == userId)?.Score),
                sheet.CheckDispute(userId, now) is null,
                sheet.CheckReport(userId, now) is null),
            [
                .. sheet.Disputes.Where(d => d.IsParty(userId))
                    .Select(d => new MyDispute(d.Id, d.Kind.ToString(), !d.IsOpen, d.IsOpen && d.TextOf(userId) is null)),
            ],
            [
                .. sheet.Disputes.Where(d => d.IsOpen && d.AskedAt is not null && sheet.AskedAbout(d).Contains(userId))
                    .Select(d => new PlayerQuestion(
                        d.Id, d.Kind.ToString(), ScoreDto.Of(d.FirstScore), ScoreDto.Of(d.SecondScore),
                        d.Kind == DisputeKind.Person ? PersonDto.Of(d.SecondPlayerId, summaries) : null,
                        sheet.Answers.SingleOrDefault(a => a.DisputeId == d.Id && a.PlayerId == userId)?.Answer.ToString())),
            ],
            now);

        ResultSideDto SideOf(Side side) => new(
            PersonDto.Of(sheet.CaptainOf(side), summaries), PersonDto.Of(sheet.ScorerOf(side), summaries), sheet.ReportOf(side) is not null);
    }
}
