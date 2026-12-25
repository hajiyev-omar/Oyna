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
using SharedKernel;

namespace Matches.Features;

/// <summary>GET /matches/mine/past: "Keçmiş" of M-24, newest first. Only matches the player was in to the end.</summary>
internal static class ListPastMatches
{
    internal sealed record Response(IReadOnlyList<MatchCard> Items, string? NextCursor);

    internal sealed record Query(Guid UserId, string? Cursor, int PageSize) : IQuery<Response>;

    internal sealed class Handler(MatchesDbContext db, TimeProvider clock) : IQueryHandler<Query, Response>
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
            return new Response(
                shown, cards.Count > query.PageSize ? Cursor.Encode(shown[^1].StartsAt, shown[^1].Id) : null);
        }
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
