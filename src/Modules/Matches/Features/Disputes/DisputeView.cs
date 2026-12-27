using System.ComponentModel;
using Matches.Data;
using Matches.Domain;
using Matches.Features.Scores;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;

namespace Matches.Features.Disputes;

internal sealed record DisputeFileDto(Guid Id, string ContentType, long SizeBytes, DateTimeOffset UploadedAt)
{
    public static DisputeFileDto Of(DisputeFile file) => new(file.Id, file.ContentType, file.SizeBytes, file.UploadedAt);
}

internal sealed record AnswerCounts(int ScoreA, int ScoreB, int SamePerson, int OtherPerson, int DontKnow, int NotAnswered)
{
    public static AnswerCounts Of(ResultSheet sheet, Dispute dispute)
    {
        var answers = sheet.Answers.Where(a => a.DisputeId == dispute.Id).ToList();
        return new AnswerCounts(
            Count(DisputeAnswerValue.ScoreA), Count(DisputeAnswerValue.ScoreB), Count(DisputeAnswerValue.SamePerson),
            Count(DisputeAnswerValue.OtherPerson), Count(DisputeAnswerValue.DontKnow), sheet.AskedAbout(dispute).Count() - answers.Count);

        int Count(DisputeAnswerValue value) => answers.Count(a => a.Answer == value);
    }
}

internal sealed record DecisionDto(
    [property: Description("ScoreA, ScoreB, Rejected or NoResult")] string Decision, string Reason, DateTimeOffset At)
{
    public static DecisionDto? Of(Dispute dispute) =>
        dispute.Decision is { } decision ? new DecisionDto(decision.ToString(), dispute.Reason!, dispute.DecidedAt!.Value) : null;
}

/// <summary>A dispute as one of its parties sees it (M-26c, M-26d): the other statement and the names of who answered are not for them.</summary>
internal sealed record DisputeView(
    Guid Id,
    long Number,
    Guid MatchId,
    [property: Description("Score or Person")] string Kind,
    PersonDto? Player,
    DateTimeOffset OpenedAt,
    bool OpenedByMe,
    DateTimeOffset DueAt,
    ScoreDto? MyScore,
    ScoreDto? OtherScore,
    PersonDto? OtherParty,
    string? Text,
    IReadOnlyList<DisputeFileDto> Files,
    AnswerCounts? Answers,
    DecisionDto? Decision)
{
    /// <param name="userId">A party.</param>
    public static async Task<DisputeView> LoadAsync(
        ResultSheet sheet, Dispute dispute, MatchesDbContext db, IPlayersQueries players, Guid userId, CancellationToken cancellationToken)
    {
        var other = dispute.Against(userId);
        var summaries = await players.GetSummariesAsync(
            [.. new[] { dispute.FirstPlayerId, dispute.SecondPlayerId }.OfType<Guid>()], cancellationToken);
        var files = await db.DisputeFiles.AsNoTracking()
            .Where(f => f.DisputeId == dispute.Id && f.PlayerId == userId)
            .OrderBy(f => f.UploadedAt).ThenBy(f => f.Id)
            .ToListAsync(cancellationToken);
        return new DisputeView(
            dispute.Id,
            dispute.Number,
            dispute.MatchId,
            dispute.Kind.ToString(),
            dispute.Kind == DisputeKind.Person ? PersonDto.Of(dispute.SecondPlayerId, summaries) : null,
            dispute.OpenedAt,
            dispute.OpenedBy == userId,
            dispute.DueAt,
            ScoreDto.Of(dispute.ScoreOf(userId)),
            ScoreDto.Of(other.Score),
            PersonDto.Of(other.PlayerId, summaries),
            dispute.TextOf(userId),
            [.. files.Select(DisputeFileDto.Of)],
            dispute.AskedAt is null ? null : AnswerCounts.Of(sheet, dispute),
            DecisionDto.Of(dispute));
    }
}
