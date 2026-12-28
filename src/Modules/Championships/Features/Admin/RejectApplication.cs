using System.ComponentModel;
using Championships.Data;
using Championships.Domain;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Common.Validation;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Championships.Features.Admin;

/// <summary>
/// POST /admin/championships/{id}/applications/{applicationId}/reject (A-13). Also an approved one until the groups are formed: its place
/// and its players are free again.
/// </summary>
internal static class RejectApplication
{
    internal sealed record Request([property: Description("Shown to the captain as is")] string Reason);

    internal sealed record Command(Guid AdminId, Guid ChampionshipId, Guid ApplicationId, string Reason) : ICommand;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator() => RuleFor(c => c.Reason).ValidReason();
    }

    internal sealed class Handler(ChampionshipsDbContext db, ChampionshipStore store) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            if (await db.FindApplicationAsync(command.ChampionshipId, command.ApplicationId, cancellationToken) is null)
            {
                return ChampionshipsErrors.ApplicationNotFound;
            }

            return await store.ChangeAsync(command.ChampionshipId, async (championship, now) =>
            {
                if (championship.CheckDecidable() is { } error)
                {
                    return error;
                }

                var application = await db.Applications.Include(a => a.Squad)
                    .SingleAsync(a => a.Id == command.ApplicationId, cancellationToken);
                if (!application.IsActive)
                {
                    return ChampionshipsErrors.ApplicationDecided;
                }

                application.Reject(command.AdminId, command.Reason, now);
                store.Log(
                    command.AdminId, AdminActionType.ApplicationRejected, championship.Id, now, application.Id, reason: command.Reason);
                return Result.Success();
            }, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{ChampionshipRoutes.AdminApplication}/reject", async (
                    Guid id,
                    Guid applicationId,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(user.UserId, id, applicationId, ReasonRules.Clean(request.Reason));
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(() => Results.NoContent(), CustomResults.Problem);
                })
                .ForAdmins()
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
