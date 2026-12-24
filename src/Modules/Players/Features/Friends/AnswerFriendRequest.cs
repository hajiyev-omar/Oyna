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

/// <summary>POST /friends/{id}/accept and /decline: the answer to a request of this player.</summary>
internal static class AnswerFriendRequest
{
    internal sealed record Command(Guid UserId, Guid PlayerId, bool Accept) : ICommand;

    internal sealed class Handler(PlayersDbContext db, TimeProvider clock) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            if (!await db.Players.AnyAsync(p => p.Id == command.UserId, cancellationToken))
            {
                return Result.Failure(PlayersErrors.ProfileNotFound);
            }

            var answered = command.Accept
                ? await FriendRequests.AcceptAsync(db, command.UserId, command.PlayerId, clock.GetUtcNow(), cancellationToken)
                : await db.Friendships.Between(command.UserId, command.PlayerId)
                    .Where(f => f.Status == FriendshipStatus.Pending && f.RequestedBy == command.PlayerId)
                    .ExecuteDeleteAsync(cancellationToken) == 1;
            if (answered)
            {
                return Result.Success();
            }

            var friends = await db.Friendships.Between(command.UserId, command.PlayerId)
                .AnyAsync(f => f.Status == FriendshipStatus.Friends, cancellationToken);
            return (command.Accept, friends) switch
            {
                (true, false) => Result.Failure(PlayersErrors.RequestNotFound),
                (false, true) => Result.Failure(PlayersErrors.AlreadyFriends),
                _ => Result.Success(),   // answered the same way before
            };
        }
    }

    private static RouteHandlerBuilder MapAnswer(IEndpointRouteBuilder app, string action, bool accept) =>
        app.MapPost($"{PlayerRoutes.Friends}/{{id:guid}}/{action}", async (
                Guid id,
                IUserContext user,
                ICommandHandler<Command> handler,
                CancellationToken cancellationToken) =>
            {
                var result = await handler.Handle(new Command(user.UserId, id, accept), cancellationToken);
                return result.Match(Results.NoContent, CustomResults.Problem);
            })
            .ForFriends()
            .Produces(StatusCodes.Status204NoContent);

    internal sealed class AcceptEndpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) => MapAnswer(app, "accept", accept: true);
    }

    internal sealed class DeclineEndpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            MapAnswer(app, "decline", accept: false).ProducesProblem(StatusCodes.Status409Conflict);
    }
}
