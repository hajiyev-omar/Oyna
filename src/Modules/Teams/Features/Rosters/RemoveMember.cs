using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;
using Teams.Data;

namespace Teams.Features.Rosters;

/// <summary>DELETE /teams/{id}/members/{playerId}: "Komandadan çıxar" of M-32.</summary>
internal static class RemoveMember
{
    internal sealed record Command(Guid UserId, Guid TeamId, Guid PlayerId) : ICommand;

    internal sealed class Handler(TeamsDbContext db) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken) =>
            await RosterStore.ChangeAsync(db, command.TeamId, roster =>
            {
                var removed = roster.Remove(command.UserId, command.PlayerId);
                if (removed is { IsSuccess: true, Value: { } member })
                {
                    db.Members.Remove(member);
                }

                return Task.FromResult<Result>(removed);
            }, cancellationToken);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapDelete($"{TeamRoutes.One}/members/{{playerId:guid}}", async (
                    Guid id,
                    Guid playerId,
                    IUserContext user,
                    ICommandHandler<Command> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id, playerId), cancellationToken);
                    return result.Match(Results.NoContent, CustomResults.Problem);
                })
                .ForRoster()
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
