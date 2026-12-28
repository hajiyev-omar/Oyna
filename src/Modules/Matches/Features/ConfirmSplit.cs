using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Matches.Data;
using Matches.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Players.Contracts;
using SharedKernel;

namespace Matches.Features;

/// <summary>PUT /matches/{id}/split (M-23, "Təsdiqlə"). Can be sent again until the start; the first time until the end.</summary>
internal static class ConfirmSplit
{
    internal sealed record Request(IReadOnlyList<Guid>? SideA, IReadOnlyList<Guid>? SideB, Guid CaptainB);

    internal sealed record Command(
        Guid UserId, Guid MatchId, IReadOnlyList<Guid> SideA, IReadOnlyList<Guid> SideB, Guid CaptainB) : ICommand<MatchView>;

    internal sealed class Handler(MatchesDbContext db, MatchStore store, IPlayersQueries players, TimeProvider clock)
        : ICommandHandler<Command, MatchView>
    {
        public async Task<Result<MatchView>> Handle(Command command, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            var result = await store.ChangeAsync(command.MatchId, playerId: null, lobby =>
                Task.FromResult(lobby.CheckSplit(command.UserId, now) is { } refused
                    ? refused
                    : lobby.Split(command.SideA, command.SideB, command.CaptainB, now)), cancellationToken);
            return result.IsSuccess
                ? (await MatchView.LoadAsync(db, players, command.MatchId, command.UserId, now, cancellationToken))!
                : result.Error;
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPut($"{MatchRoutes.One}/split", async (
                    Guid id, Request request, IUserContext user, ICommandHandler<Command, MatchView> handler, CancellationToken cancellationToken) =>
                {
                    var command = new Command(user.UserId, id, request.SideA ?? [], request.SideB ?? [], request.CaptainB);
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForCaptain()
                .Produces<MatchView>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
