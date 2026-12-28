using System.ComponentModel;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Matches.Data;
using Matches.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;
using SharedKernel;

namespace Matches.Features;

/// <summary>GET /matches/mine/past: "Keçmiş" of M-24, newest first. Only matches the player was in to the end.</summary>
internal static class ListPastMatches
{
    /// <param name="RatingChange">Null before Final, for a new player and when the match changed nothing.</param>
    internal sealed record ResultPart(
        [property: Description("AwaitingScores, OneSubmitted, Disputed, Accepted or Final")] string Status,
        [property: Description("Agreed, Timeout, Admin or NoResult")] string? Source,
        int? ScoreA,
        int? ScoreB,
        string? MySide,
        [property: Description("Win, Draw or Loss")] string? Outcome,
        int? RatingChange)
    {
        public static ResultPart Of(ResultSheet sheet, Guid userId, int? ratingChange)
        {
            var (result, side) = (sheet.Result, sheet.SideOf(userId));
            var ahead = (result.ScoreA - result.ScoreB) * (side == Side.B ? -1 : 1);
            return new ResultPart(
                result.Status.ToString(), result.Source?.ToString(), result.ScoreA, result.ScoreB, side?.ToString(),
                side is null || ahead is null ? null : ahead > 0 ? "Win" : ahead == 0 ? "Draw" : "Loss",
                ratingChange);
        }
    }

    internal sealed record PastMatchCard : MatchCard
    {
        public PastMatchCard(MatchCard card, ResultPart? result, string? actionNeeded)
            : base(card) => (Result, ActionNeeded) = (result, actionNeeded);

        public ResultPart? Result { get; }

        [Description("SendScore, WriteStatement or AnswerQuestion: what the match waits for from the caller")]
        public string? ActionNeeded { get; }
    }

    internal sealed record Response(IReadOnlyList<PastMatchCard> Items, string? NextCursor);

    internal sealed record Query(Guid UserId, string? Cursor, int PageSize) : IQuery<Response>;

    internal sealed class Handler(MatchesDbContext db, ResultStore results, IPlayersQueries players, TimeProvider clock) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (Paging.Check(page: 1, query.PageSize) is { } invalidPage)
            {
                return invalidPage;
            }

            var now = clock.GetUtcNow();
            var matches = db.Matches.Where(m => (m.Status != MatchStatus.Active || m.EndsAt <= now)
                && db.Seats.Any(s => s.MatchId == m.Id && s.PlayerId == query.UserId
                    && s.Status == (m.Status == MatchStatus.Cancelled ? SeatStatus.Released : SeatStatus.Taken)));
            if (query.Cursor is not null)
            {
                if (!Cursor.TryDecodeTime(query.Cursor, out var lastAt, out var lastId))
                {
                    return MatchesErrors.InvalidCursor;
                }

                matches = matches.Where(m => m.StartsAt < lastAt || (m.StartsAt == lastAt && m.Id.CompareTo(lastId) < 0));
            }

            var cards = await MatchCard.LoadAsync(
                db,
                matches.OrderByDescending(m => m.StartsAt).ThenByDescending(m => m.Id).Take(query.PageSize + 1),
                query.UserId, now, cancellationToken);
            var shown = cards.Take(query.PageSize).ToList();

            Guid[] ids = [.. shown.Where(c => c.Status != nameof(MatchStatus.Cancelled)).Select(c => c.Id)];
            var sheets = await results.ReadAsync(ids, cancellationToken);
            var changes = await players.GetRatingChangesAsync(query.UserId, ids, cancellationToken);
            return new Response(
                [
                    .. shown.Select(c => sheets.TryGetValue(c.Id, out var sheet)
                        ? new PastMatchCard(
                            c, ResultPart.Of(sheet, query.UserId, changes.GetValueOrDefault(c.Id)?.Delta), ActionOf(sheet, query.UserId, now))
                        : new PastMatchCard(c, result: null, actionNeeded: null)),
                ],
                cards.Count > query.PageSize ? Cursor.Encode(shown[^1].StartsAt, shown[^1].Id) : null);
        }

        private static string? ActionOf(ResultSheet sheet, Guid userId, DateTimeOffset now) =>
            sheet.CheckScore(userId, now) is null ? "SendScore"
            : sheet.Disputes.Any(d => ResultSheet.NeedsStatement(d, userId)) ? "WriteStatement"
            : sheet.QuestionsTo(userId).Any(d => sheet.AnswerOf(d, userId) is null) ? "AnswerQuestion"
            : null;
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{MatchRoutes.Matches}/mine/past", async (
                    IUserContext user,
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken,
                    [FromQuery(Name = "cursor"), Description("nextCursor of the page before")] string? cursor = null,
                    [FromQuery(Name = "pageSize")] int pageSize = Paging.DefaultPageSize) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, cursor, pageSize), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForMatches()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
