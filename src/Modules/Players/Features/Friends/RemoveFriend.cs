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

/// <summary>DELETE /friends/{id}: ends the friendship for both. An open request stays.</summary>
internal static class RemoveFriend
{
    internal sealed record Command(Guid UserId, Guid PlayerId) : ICommand;

    internal sealed class Handler(PlayersDbContext db) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            if (!await db.Players.AnyAsync(p => p.Id == command.UserId, cancellationToken))
            {
                return Result.Failure(PlayersErrors.ProfileNotFound);
            }

            await db.Friendships.Between(command.UserId, command.PlayerId)
                .Where(f => f.Status == FriendshipStatus.Friends)
                .ExecuteDeleteAsync(cancellationToken);
            return Result.Success();
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapDelete($"{PlayerRoutes.Friends}/{{id:guid}}", async (
                    Guid id,
                    IUserContext user,
                    ICommandHandler<Command> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id), cancellationToken);
                    return result.Match(Results.NoContent, CustomResults.Problem);
                })
                .ForFriends()
                .Produces(StatusCodes.Status204NoContent);
    }
}
