using Championships.Data;
using Championships.Domain;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Championships.Features.Admin;

/// <summary>DELETE /admin/championships/{id}: only a draft. Nobody has seen it, and only the line in the log stays.</summary>
internal static class DeleteDraft
{
    internal sealed record Command(Guid AdminId, Guid Id) : ICommand;

    internal sealed class Handler(ChampionshipsDbContext db, ChampionshipStore store) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken) =>
            await store.ChangeAsync(command.Id, (championship, now) =>
            {
                if (championship.Status != ChampionshipStatus.Draft)
                {
                    return Task.FromResult<Result>(championship.WrongStatus());
                }

                db.Championships.Remove(championship);
                store.Log(command.AdminId, AdminActionType.DraftDeleted, championship.Id, now, details: championship.NameAz);
                return Task.FromResult(Result.Success());
            }, cancellationToken);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapDelete(ChampionshipRoutes.AdminOne, async (
                    Guid id, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id), cancellationToken);
                    return result.Match(() => Results.NoContent(), CustomResults.Problem);
                })
                .ForAdmins()
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
