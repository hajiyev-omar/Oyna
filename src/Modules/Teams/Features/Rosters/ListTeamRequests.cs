using System.ComponentModel;
using System.Globalization;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;
using SharedKernel;
using Teams.Data;
using Teams.Domain;

namespace Teams.Features.Rosters;

/// <summary>GET /teams/{id}/requests: "Sorğular" of M-32, oldest first.</summary>
internal static class ListTeamRequests
{
    internal sealed record Item(Guid Id, string Name, string Position, int? Rating, bool IsNew, DateTimeOffset RequestedAt);

    internal sealed record Response(IReadOnlyList<Item> Items, string? NextCursor, int Total);

    internal sealed record Query(Guid UserId, Guid TeamId, string? Cursor, int PageSize) : IQuery<Response>;

    internal sealed class Handler(TeamsDbContext db, IPlayersQueries players) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (Paging.Check(page: 1, query.PageSize) is { } invalid)
            {
                return invalid;
            }

            if (!await db.Teams.AnyAsync(t => t.Id == query.TeamId, cancellationToken))
            {
                return TeamsErrors.TeamNotFound;
            }

            if (!await db.Members.AnyAsync(
                    m => m.TeamId == query.TeamId && m.PlayerId == query.UserId && m.Role != TeamRole.Player, cancellationToken))
            {
                return TeamsErrors.NotAllowed;
            }

            var requests = db.OpenJoins.AsNoTracking().Where(j => j.TeamId == query.TeamId && j.Kind == JoinKind.Request);
            var page = requests;
            if (query.Cursor is not null)
            {
                if (!Cursor.TryDecode(query.Cursor, out var first, out var lastId)
                    || !DateTimeOffset.TryParseExact(first, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                {
                    return TeamsErrors.InvalidCursor;
                }

                var lastAt = parsed.ToUniversalTime();
                page = requests.Where(j => j.CreatedAt > lastAt || (j.CreatedAt == lastAt && j.PlayerId.CompareTo(lastId) > 0));
            }

            var total = await requests.CountAsync(cancellationToken);
            var rows = await page.OrderBy(j => j.CreatedAt).ThenBy(j => j.PlayerId)
                .Take(query.PageSize + 1)
                .ToListAsync(cancellationToken);
            var shown = rows.Take(query.PageSize).ToList();
            var summaries = await players.GetSummariesAsync([.. shown.Select(j => j.PlayerId)], cancellationToken);
            var next = rows.Count > query.PageSize
                ? Cursor.Encode(shown[^1].CreatedAt.ToString("O", CultureInfo.InvariantCulture), shown[^1].PlayerId)
                : null;
            return new Response(
                [
                    .. shown.Select(j =>
                    {
                        var player = summaries[j.PlayerId];
                        return new Item(j.PlayerId, player.Name, player.Position, player.Rating, player.IsNew, j.CreatedAt);
                    }),
                ],
                next,
                total);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet($"{TeamRoutes.One}/requests", async (
                    Guid id,
                    [Description("nextCursor of the page before")] string? cursor,
                    IUserContext user,
                    IQueryHandler<Query, Response> handler,
                    CancellationToken cancellationToken,
                    int pageSize = Paging.DefaultPageSize) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, id, cursor, pageSize), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForRoster()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status403Forbidden);
    }
}
