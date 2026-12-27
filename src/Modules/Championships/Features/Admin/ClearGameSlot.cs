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

/// <summary>DELETE /admin/championships/{id}/games/{gameId}/slot. Also stops a change that is not done yet.</summary>
internal static class ClearGameSlot
{
    internal sealed record Command(Guid AdminId, Guid Id, Guid GameId) : ICommand<AdminGameView>;

    internal sealed class Handler(GameStore store, GameViews views) : ICommandHandler<Command, AdminGameView>
    {
        public async Task<Result<AdminGameView>> Handle(Command command, CancellationToken cancellationToken)
        {
            var result = await store.ChangeAsync(
                command.Id,
                (tournament, _) => tournament.Find(command.GameId) is { } game
                    ? tournament.Clear(game, command.AdminId)
                    : ChampionshipsErrors.GameNotFound,
                cancellationToken);
            return result.IsFailure ? result.Error : await views.AdminOneAsync(command.Id, command.GameId, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapDelete($"{ChampionshipRoutes.AdminGame}/slot", async (
                    Guid id,
                    Guid gameId,
                    IUserContext user,
                    ICommandHandler<Command, AdminGameView> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id, gameId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForGameActions();
    }
}
