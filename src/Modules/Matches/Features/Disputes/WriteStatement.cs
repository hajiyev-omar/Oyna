using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Common.Validation;
using FluentValidation;
using Matches.Data;
using Matches.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Players.Contracts;
using SharedKernel;

namespace Matches.Features.Disputes;

/// <summary>PUT /disputes/{id}/statement ("Nə olub?" of M-26c). The last text before the decision counts.</summary>
internal static class WriteStatement
{
    internal sealed record Request(string Text);

    internal sealed record Command(Guid UserId, Guid DisputeId, string Text) : ICommand<DisputeView>;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator() => RuleFor(c => c.Text).ValidStatement();
    }

    internal sealed class Handler(ResultStore results, MatchesDbContext db, IPlayersQueries players) : ICommandHandler<Command, DisputeView>
    {
        public async Task<Result<DisputeView>> Handle(Command command, CancellationToken cancellationToken)
        {
            var result = await results.ChangeDisputeAsync(command.DisputeId, (_, dispute) =>
            {
                if (!dispute.IsParty(command.UserId))
                {
                    return MatchesErrors.DisputeNotFound;
                }

                if (!dispute.IsOpen)
                {
                    return MatchesErrors.DisputeDecided;
                }

                dispute.Write(command.UserId, command.Text);
                return Result.Success();
            }, cancellationToken);
            if (result.IsFailure)
            {
                return result.Error;
            }

            var (sheet, saved) = (await results.ReadDisputeAsync(command.DisputeId, cancellationToken))!.Value;
            return await DisputeView.LoadAsync(sheet, saved, db, players, command.UserId, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPut($"{DisputeRoutes.One}/statement", async (
                    Guid id,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, DisputeView> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(
                        new Command(user.UserId, id, ReasonRules.Clean(request.Text)), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForParties()
                .Produces<DisputeView>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
