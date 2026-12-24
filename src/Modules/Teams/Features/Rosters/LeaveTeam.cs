using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;
using Teams.Data;
using Teams.Domain;

namespace Teams.Features.Rosters;

/// <summary>POST /teams/{id}/leave. The captain hands the captaincy over first.</summary>
internal static class LeaveTeam
{
    internal sealed record Command(Guid UserId, Guid TeamId) : ICommand;

    internal sealed class Handler(TeamsDbContext db) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken) =>
            await RosterStore.ChangeAsync(db, command.TeamId, roster =>
            {
                var member = roster.Find(command.UserId);
                if (member?.Role == TeamRole.Captain)
                {
                    return Task.FromResult<Result>(TeamsErrors.CaptainCannotLeave);
                }

                if (member is not null)
                {
                    db.Members.Remove(member);
                }

                return Task.FromResult(Result.Success());
            }, cancellationToken);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{TeamRoutes.One}/leave", async (
                    Guid id,
                    IUserContext user,
                    ICommandHandler<Command> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id), cancellationToken);
                    return result.Match(Results.NoContent, CustomResults.Problem);
                })
                .ForRoster()
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
