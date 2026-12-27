using System.ComponentModel;
using Common.Endpoints;
using Common.Messaging;
using Matches.Data;
using Matches.Domain;
using Matches.Features.Scores;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;
using SharedKernel;

namespace Matches.Features.Disputes.Admin;

internal sealed record DisputeMatchDto(Guid Id, DateTimeOffset StartsAt, string ComplexName, string FieldName, string Format)
{
    public static DisputeMatchDto Of(Match match) => new(match.Id, match.StartsAt, match.ComplexName, match.FieldName, match.Format);
}

internal sealed record OpenerDto(Guid Id, string Name, string? Side, [property: Description("Of the match or of side B")] bool IsCaptain)
{
    public static OpenerDto Of(Dispute dispute, Match match, Side? side, IReadOnlyDictionary<Guid, PlayerSummary> players) => new(
        dispute.OpenedBy, players[dispute.OpenedBy].Name, side?.ToString(),
        dispute.OpenedBy == match.CaptainId || dispute.OpenedBy == match.SideBCaptainId);
}

/// <summary>GET /admin/disputes/{id}: both statements, who entered and what the players say (A-10).</summary>
internal static class GetDisputeForAdmin
{
    internal sealed record Party(PersonDto? Player, ScoreDto? Score, string? Text, IReadOnlyList<DisputeFileDto> Files);

    internal sealed record Entry(
        PersonDto Player,
        string? Side,
        DateTimeOffset EnteredAt,
        [property: Description("Qr or Manual")] string Method,
        [property: Description("PhoneOff, NoPhone, CodeNotRead or Other")] string? ManualReason,
        bool IsOffline,
        string StaffName);

    internal sealed record PlayerAnswer(PersonDto Player, string Answer, DateTimeOffset At);

    internal sealed record Question(DateTimeOffset AskedAt, AnswerCounts Counts, IReadOnlyList<PlayerAnswer> Answers);

    internal sealed record Response(
        Guid Id,
        long Number,
        string Kind,
        DisputeMatchDto Match,
        OpenerDto OpenedBy,
        DateTimeOffset OpenedAt,
        DateTimeOffset DueAt,
        PersonDto? Player,
        Party First,
        Party Second,
        IReadOnlyList<Entry> Entries,
        int EnteredCount,
        int SeatCount,
        Question? Question,
        DecisionDto? Decision);

    internal sealed record Query(Guid DisputeId) : IQuery<Response>;

    internal sealed class Handler(ResultStore results, MatchesDbContext db, IPlayersQueries players) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (await results.ReadDisputeAsync(query.DisputeId, cancellationToken) is not var (sheet, dispute))
            {
                return MatchesErrors.DisputeNotFound;
            }

            var files = await db.DisputeFiles.AsNoTracking()
                .Where(f => f.DisputeId == dispute.Id)
                .OrderBy(f => f.UploadedAt).ThenBy(f => f.Id)
                .ToListAsync(cancellationToken);
            var seats = sheet.Lobby.Taken.ToList();
            var entries = sheet.Attendance.Entries;
            var summaries = await players.GetSummariesAsync(
                [.. seats.Select(s => s.PlayerId).Union(entries.Select(e => e.PlayerId))], cancellationToken);
            return new Response(
                dispute.Id,
                dispute.Number,
                dispute.Kind.ToString(),
                DisputeMatchDto.Of(sheet.Match),
                OpenerDto.Of(dispute, sheet.Match, sheet.SideOf(dispute.OpenedBy), summaries),
                dispute.OpenedAt,
                dispute.DueAt,
                dispute.Kind == DisputeKind.Person ? PersonOf(dispute.SecondPlayerId) : null,
                PartyOf(dispute.FirstPlayerId, dispute.FirstScore, dispute.FirstText),
                PartyOf(dispute.SecondPlayerId, dispute.SecondScore, dispute.SecondText),
                [
                    .. entries.Select(e => new Entry(
                        PersonOf(e.PlayerId)!, sheet.SideOf(e.PlayerId)?.ToString(), e.EnteredAt, e.Method, e.ManualReason, e.IsOffline, e.StaffName)),
                ],
                seats.Count(s => sheet.HasEntered(s.PlayerId)),
                seats.Count,
                dispute.AskedAt is { } askedAt
                    ? new Question(
                        askedAt,
                        AnswerCounts.Of(sheet, dispute),
                        [
                            .. sheet.Answers.Where(a => a.DisputeId == dispute.Id).OrderBy(a => a.AnsweredAt)
                                .Select(a => new PlayerAnswer(PersonOf(a.PlayerId)!, a.Answer.ToString(), a.AnsweredAt)),
                        ])
                    : null,
                DecisionDto.Of(dispute));

            PersonDto? PersonOf(Guid? id) => PersonDto.Of(id, summaries);

            Party PartyOf(Guid? id, Score? score, string? text) => new(
                PersonOf(id), ScoreDto.Of(score), text, [.. files.Where(f => f.PlayerId == id).Select(DisputeFileDto.Of)]);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(DisputeRoutes.AdminOne, async (
                    Guid id, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForAdmins()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
