using Common.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Players.Data;
using Players.Domain;

namespace Players.Features;

/// <summary>The caller's own profile: the answer of every /players/me request except the photo itself.</summary>
internal sealed record MyProfile(
    Guid Id,
    string Name,
    string Position,
    string District,
    int? Rating,
    bool IsNew,
    DateTimeOffset? PhotoUpdatedAt,
    int FriendCount,
    int RequestCount,
    DateTimeOffset CreatedAt)
{
    public static async Task<MyProfile?> LoadAsync(
        PlayersDbContext db, Guid userId, int newMatches, CancellationToken cancellationToken)
    {
        var player = await db.Players.AsNoTracking().SingleOrDefaultAsync(p => p.Id == userId, cancellationToken);
        if (player is null)
        {
            return null;
        }

        var friends = await db.Friendships.FriendIdsOf(userId).CountAsync(cancellationToken);
        var requests = await db.Friendships.RequestsTo(userId).CountAsync(cancellationToken);
        return new MyProfile(
            player.Id,
            player.Name,
            player.Position.ToString(),
            player.District,
            player.VisibleRating(newMatches),
            player.IsNew(newMatches),
            player.SelfieUpdatedAt,
            friends,
            requests,
            player.CreatedAt);
    }
}

/// <summary>Another player as the caller sees them (M-09). No phone here, ever.</summary>
internal sealed record PlayerCard(
    Guid Id, string Name, string Position, string District, int? Rating, bool IsNew, int PlaysSince, string Friendship)
{
    public static PlayerCard Of(Player player, FriendshipView friendship, int newMatches) => new(
        player.Id,
        player.Name,
        player.Position.ToString(),
        player.District,
        player.VisibleRating(newMatches),
        player.IsNew(newMatches),
        BakuTime.Local(player.CreatedAt).Year,
        friendship.ToString());
}

/// <summary>A row of the friends and of the requests (M-10).</summary>
internal sealed record FriendItem(Guid Id, string Name, string Position, string District, int? Rating, bool IsNew)
{
    public static FriendItem Of(Player player, int newMatches) => new(
        player.Id,
        player.Name,
        player.Position.ToString(),
        player.District,
        player.VisibleRating(newMatches),
        player.IsNew(newMatches));
}

internal sealed record FriendPage(IReadOnlyList<FriendItem> Items, string? NextCursor, int Total);

internal static class FriendshipQueries
{
    public static IQueryable<Friendship> Between(this IQueryable<Friendship> friendships, Guid a, Guid b)
    {
        var (low, high) = Friendship.Pair(a, b);
        return friendships.Where(f => f.LowId == low && f.HighId == high);
    }

    public static IQueryable<Guid> FriendIdsOf(this IQueryable<Friendship> friendships, Guid userId) => friendships
        .Where(f => (f.LowId == userId || f.HighId == userId) && f.Status == FriendshipStatus.Friends)
        .Select(f => f.LowId == userId ? f.HighId : f.LowId);

    /// <summary>Waiting for this player's answer.</summary>
    public static IQueryable<Friendship> RequestsTo(this IQueryable<Friendship> friendships, Guid userId) => friendships
        .Where(f => (f.LowId == userId || f.HighId == userId)
            && f.Status == FriendshipStatus.Pending && f.RequestedBy != userId);
}

internal static class PlayerLock
{
    /// <summary>Row lock: a new name and a new photo cannot overwrite each other.</summary>
    public static async Task<Player?> ByIdAsync(PlayersDbContext db, Guid id, CancellationToken cancellationToken) =>
        (await db.Players.FromSql($"SELECT *, xmin FROM players.players WHERE id = {id} FOR UPDATE")
            .ToListAsync(cancellationToken)).SingleOrDefault();
}

internal static class PlayerRoutes
{
    public const string Players = "players";
    public const string Me = "players/me";
    public const string Friends = "friends";

    public static RouteHandlerBuilder ForPlayers(this RouteHandlerBuilder route) =>
        route.WithTags("Players").RequireAuthorization().Produces(StatusCodes.Status401Unauthorized);

    /// <summary>The caller needs a profile: 404 <c>Players.ProfileNotFound</c>.</summary>
    public static RouteHandlerBuilder ForFriends(this RouteHandlerBuilder route) =>
        route.WithTags("Friends")
            .RequireAuthorization()
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
}
