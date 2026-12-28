using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Players.Data;
using Players.Domain;
using SharedKernel;

namespace Players.Features.Friends;

/// <summary>POST /friends/{id}/request. Asking a player who has already asked the caller accepts their request.</summary>
internal static class SendFriendRequest
{
    private const int MaxAttempts = 5;

    internal sealed record Command(Guid UserId, Guid PlayerId) : ICommand<Response>;

    internal sealed record Response(string Friendship);

    internal sealed class Handler(PlayersDbContext db, TimeProvider clock) : ICommandHandler<Command, Response>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            if (command.UserId == command.PlayerId)
            {
                return PlayersErrors.CannotBefriendSelf;
            }

            var present = await db.Players
                .Where(p => p.Id == command.UserId || p.Id == command.PlayerId)
                .Select(p => p.Id)
                .ToListAsync(cancellationToken);
            if (!present.Contains(command.UserId))
            {
                return PlayersErrors.ProfileNotFound;
            }

            if (!present.Contains(command.PlayerId))
            {
                return PlayersErrors.PlayerNotFound;
            }

            // Each step is one atomic statement. The row can disappear between them (declined or removed): start again.
            for (var attempt = 0; attempt < MaxAttempts; attempt++)
            {
                if (await StepAsync(command, cancellationToken) is { } friendship)
                {
                    return new Response(friendship.ToString());
                }
            }

            return Error.Failure("Players.RequestUnstable", "The friendship kept changing.");
        }

        private async Task<FriendshipView?> StepAsync(Command command, CancellationToken cancellationToken)
        {
            var (low, high) = Friendship.Pair(command.UserId, command.PlayerId);
            var now = clock.GetUtcNow();
            var inserted = await db.Database.ExecuteSqlAsync($"""
                INSERT INTO players.friendships (low_id, high_id, requested_by, status, requested_at)
                VALUES ({low}, {high}, {command.UserId}, 'Pending', {now})
                ON CONFLICT (low_id, high_id) DO NOTHING
                """, cancellationToken);
            if (inserted == 1)
            {
                return FriendshipView.RequestSent;
            }

            if (await FriendRequests.AcceptAsync(db, command.UserId, command.PlayerId, now, cancellationToken))
            {
                return FriendshipView.Friends;
            }

            var current = await db.Friendships.AsNoTracking().Between(command.UserId, command.PlayerId)
                .SingleOrDefaultAsync(cancellationToken);
            return current?.SeenBy(command.UserId) is { } view and not FriendshipView.RequestReceived ? view : null;
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{PlayerRoutes.Friends}/{{id:guid}}/request", async (
                    Guid id,
                    IUserContext user,
                    ICommandHandler<Command, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForFriends()
                .RequireRateLimiting(RateLimitPolicies.FriendRequests)
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status409Conflict)
                .Produces(StatusCodes.Status429TooManyRequests);
    }
}

internal static class FriendRequests
{
    /// <summary>False when there is no open request from <paramref name="from"/>.</summary>
    public static async Task<bool> AcceptAsync(
        PlayersDbContext db, Guid userId, Guid from, DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.Friendships.Between(userId, from)
            .Where(f => f.Status == FriendshipStatus.Pending && f.RequestedBy == from)
            .ExecuteUpdateAsync(
                set => set.SetProperty(f => f.Status, FriendshipStatus.Friends).SetProperty(f => f.AcceptedAt, now),
                cancellationToken) == 1;
}
