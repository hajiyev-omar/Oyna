using System.ComponentModel.DataAnnotations;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;
using Teams.Data;
using Teams.Domain;

namespace Teams.Features.Rosters;

/// <summary>PUT /teams/{id}/members/{playerId}/role: "Müavin et" of M-32 and back. The captaincy has its own request.</summary>
internal static class SetMemberRole
{
    internal sealed record Request([property: AllowedValues("Deputy", "Player")] string Role);

    internal sealed record Command(Guid UserId, Guid TeamId, Guid PlayerId, string Role) : ICommand;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator() => RuleFor(c => c.Role).Must(r => r is nameof(TeamRole.Deputy) or nameof(TeamRole.Player))
            .WithMessage("The role is Deputy or Player.");
    }

    internal sealed class Handler(TeamsDbContext db) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken) =>
            await RosterStore.ChangeAsync(db, command.TeamId, roster => Task.FromResult(Set(roster, command)), cancellationToken);

        private static Result Set(Roster roster, Command command)
        {
            if (!roster.IsCaptain(command.UserId))
            {
                return TeamsErrors.NotAllowed;
            }

            if (roster.Find(command.PlayerId) is not { } member)
            {
                return TeamsErrors.MemberNotFound;
            }

            if (member.Role == TeamRole.Captain)
            {
                return TeamsErrors.IsCaptain;
            }

            member.Role = Enum.Parse<TeamRole>(command.Role);
            return Result.Success();
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPut($"{TeamRoutes.One}/members/{{playerId:guid}}/role", async (
                    Guid id,
                    Guid playerId,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id, playerId, request.Role), cancellationToken);
                    return result.Match(Results.NoContent, CustomResults.Problem);
                })
                .ForRoster()
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
