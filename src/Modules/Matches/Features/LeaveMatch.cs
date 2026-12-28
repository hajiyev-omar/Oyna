using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Matches.Data;
using Matches.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Matches.Features;

/// <summary>POST /matches/{id}/leave (M-28, M-28b). A late leave is only recorded; the rating changes with the result of the match.</summary>
internal static class LeaveMatch
{
    internal sealed record Command(Guid UserId, Guid MatchId) : ICommand<Response>;

    internal sealed record Response(bool IsLate);

    internal sealed class Handler(MatchStore store, TimeProvider clock) : ICommandHandler<Command, Response>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            var isLate = false;
            var result = await store.ChangeAsync(command.MatchId, command.UserId, async lobby =>
            {
                if (await store.HasEnteredAsync(lobby, command.UserId, cancellationToken))
                {
                    return MatchesErrors.AlreadyEntered;
                }

                var left = lobby.Leave(command.UserId, clock.GetUtcNow());
                isLate = left.IsSuccess && left.Value;
                return left;
            }, cancellationToken);
            return result.IsSuccess ? new Response(isLate) : result.Error;
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{MatchRoutes.One}/leave", async (
                    Guid id, IUserContext user, ICommandHandler<Command, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForLobby()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
