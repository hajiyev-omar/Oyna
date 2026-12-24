using System.ComponentModel;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Common.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Players.Data;
using Players.Domain;
using SharedKernel;

namespace Players.Features;

/// <summary>GET /players?search=: find someone to add as a friend.</summary>
internal static class SearchPlayers
{
    private const int MaxResults = 20;

    internal sealed record Query(Guid UserId, string? Search) : IQuery<IReadOnlyList<PlayerCard>>;

    internal sealed class Handler(PlayersDbContext db, IOptions<PlayersOptions> options)
        : IQueryHandler<Query, IReadOnlyList<PlayerCard>>
    {
        public async Task<Result<IReadOnlyList<PlayerCard>>> Handle(Query query, CancellationToken cancellationToken)
        {
            if (NameSearch.Parse(query.Search) is not { } folded)
            {
                return PlayersErrors.InvalidSearch;
            }

            var players = await db.Players.AsNoTracking()
                .Where(p => p.Id != query.UserId && p.NameSearch.Contains(folded))
                .OrderBy(p => p.NameSearch).ThenBy(p => p.Id)
                .Take(MaxResults)
                .ToListAsync(cancellationToken);

            var ids = players.Select(p => p.Id).ToList();
            var friendships = await db.Friendships.AsNoTracking()
                .Where(f => (f.LowId == query.UserId && ids.Contains(f.HighId)) || (f.HighId == query.UserId && ids.Contains(f.LowId)))
                .ToDictionaryAsync(f => f.LowId == query.UserId ? f.HighId : f.LowId, cancellationToken);

            return players.Select(p => PlayerCard.Of(
                p,
                friendships.TryGetValue(p.Id, out var friendship) ? friendship.SeenBy(query.UserId) : FriendshipView.None,
                options.Value.NewMatches)).ToList();
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(PlayerRoutes.Players, async (
                    [Description("Part of the name, 2 to 40 characters")] string? search,
                    IUserContext user,
                    IQueryHandler<Query, IReadOnlyList<PlayerCard>> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId, search), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForPlayers()
                .Produces<IReadOnlyList<PlayerCard>>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}

internal static class NameSearch
{
    /// <summary>The folded text to look for, or null when it is too short or too long.</summary>
    public static string? Parse(string? search) =>
        NameText.Fold(search ?? string.Empty) is { Length: >= PlayerName.MinLength and <= PlayerName.MaxLength } folded
        && !folded.Contains('\0')
            ? folded
            : null;
}
