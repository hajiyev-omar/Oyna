using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Matches.Data;
using Matches.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Matches.Features.Disputes.Admin;

/// <summary>POST /admin/disputes/{id}/ask ("Oyunçulardan soruş"). The players find the question in the result of the match.</summary>
internal static class AskPlayers
{
    internal sealed record Command(Guid AdminId, Guid DisputeId) : ICommand;

    internal sealed class Handler(ResultStore results, MatchesDbContext db, TimeProvider clock) : ICommandHandler<Command>
    {
        public Task<Result> Handle(Command command, CancellationToken cancellationToken) =>
            results.ChangeDisputeAsync(command.DisputeId, (_, dispute) =>
            {
                if (!dispute.IsOpen)
                {
                    return MatchesErrors.DisputeDecided;
                }

                if (dispute.AskedAt is null)
                {
                    var now = clock.GetUtcNow();
                    dispute.Ask(now);
                    db.AdminActions.Add(new AdminAction
                    {
                        Id = Guid.NewGuid(),
                        AdminId = command.AdminId,
                        Action = AdminActionType.DisputeAsked,
                        DisputeId = dispute.Id,
                        MatchId = dispute.MatchId,
                        At = now,
                    });
                }

                return Result.Success();
            }, cancellationToken);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{DisputeRoutes.AdminOne}/ask", async (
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
