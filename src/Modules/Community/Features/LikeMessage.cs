using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Community.Data;
using Community.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;
using SharedKernel;

namespace Community.Features;

/// <summary>
/// PUT and DELETE /forum/messages/{id}/like (M-40). The primary key allows one like per player, so repeats and parallel requests need no
/// lock. The number is counted, never stored.
/// </summary>
internal static class LikeMessage
{
    internal sealed record Command(Guid UserId, Guid MessageId, bool IsLiked) : ICommand;

    internal sealed class Handler(CommunityDbContext db, IPlayersQueries players, TimeProvider clock) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            if (!await players.HasProfileAsync(command.UserId, cancellationToken))
            {
                return CommunityErrors.ProfileNotFound;
            }

            var message = await db.Messages.AsNoTracking().SingleOrDefaultAsync(m => m.Id == command.MessageId, cancellationToken);
            if (message is null)
            {
                return CommunityErrors.MessageNotFound;
            }

            if (message.IsHidden)
            {
                return CommunityErrors.MessageHidden;   // the likes come back with it as they were
            }

            if (command.IsLiked)
            {
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO community.likes (message_id, player_id, at) VALUES ({message.Id}, {command.UserId}, {clock.GetUtcNow()})
                    ON CONFLICT DO NOTHING
                    """, cancellationToken);
            }
            else
            {
                await db.Likes.Where(l => l.MessageId == message.Id && l.PlayerId == command.UserId).ExecuteDeleteAsync(cancellationToken);
            }

            return Result.Success();
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            Map(app.MapPut($"{ForumRoutes.Message}/like", (Guid id, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                SendAsync(new Command(user.UserId, id, IsLiked: true), handler, cancellationToken)));
            Map(app.MapDelete($"{ForumRoutes.Message}/like", (Guid id, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                SendAsync(new Command(user.UserId, id, IsLiked: false), handler, cancellationToken)));
        }

        private static async Task<IResult> SendAsync(Command command, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
            (await handler.Handle(command, cancellationToken)).Match(() => Results.NoContent(), CustomResults.Problem);

        private static void Map(RouteHandlerBuilder route) =>
            route.ForPlayers()
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
