using System.ComponentModel;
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

/// <summary>DELETE /admin/championships/{id}/games/{gameId}/result.</summary>
internal static class RemoveGameResult
{
    internal sealed record Command(Guid AdminId, Guid Id, Guid GameId, int ResultNo) : ICommand<AdminGameView>;

    internal sealed class Handler(GameStore store, GameViews views) : ICommandHandler<Command, AdminGameView>
    {
        public async Task<Result<AdminGameView>> Handle(Command command, CancellationToken cancellationToken)
        {
            var result = await store.ChangeAsync(
                command.Id,
                (tournament, now) => tournament.Find(command.GameId) is { } game
                    ? tournament.RemoveResult(game, command.ResultNo, command.AdminId, now)
                    : ChampionshipsErrors.GameNotFound,
                cancellationToken);
            return result.IsFailure ? result.Error : await views.AdminOneAsync(command.Id, command.GameId, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapDelete($"{ChampionshipRoutes.AdminGame}/result", async (
                    Guid id,
                    Guid gameId,
                    [Description("What the admin sees now")] int resultNo,
                    IUserContext user,
                    ICommandHandler<Command, AdminGameView> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id, gameId, resultNo), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForGameActions()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
