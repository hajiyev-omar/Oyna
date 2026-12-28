using System.ComponentModel.DataAnnotations;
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
using SharedKernel;

namespace Matches.Features.Disputes.Admin;

/// <summary>
/// POST /admin/disputes/{id}/decide ("Qərarı ver"), once. With the last open dispute the result becomes final, and the event
/// for the rating goes out in the same transaction.
/// </summary>
internal static class DecideDispute
{
    internal sealed record Request(
        [property: AllowedValues("ScoreA", "ScoreB", "Rejected", "NoResult")] string Decision, string Reason);

    internal sealed record Command(Guid AdminId, Guid DisputeId, string Decision, string Reason) : ICommand;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.Decision).Must(d => ExactEnum.Parse<DisputeDecision>(d) is not null)
                .WithMessage($"The decision is one of: {string.Join(", ", Enum.GetNames<DisputeDecision>())}.");
            RuleFor(c => c.Reason).ValidReason();
        }
    }

    internal sealed class Handler(ResultStore results, MatchesDbContext db, TimeProvider clock) : ICommandHandler<Command>
    {
        public Task<Result> Handle(Command command, CancellationToken cancellationToken) =>
            results.ChangeDisputeAsync(command.DisputeId, (sheet, dispute) =>
            {
                var now = clock.GetUtcNow();
                var decision = ExactEnum.Parse<DisputeDecision>(command.Decision)!.Value;
                var closed = sheet.Decide(dispute, decision, command.AdminId, command.Reason, now);
                if (closed.IsFailure)
                {
                    return closed.Error;
                }

                db.AdminActions.AddRange(closed.Value.Select(d => new AdminAction
                {
                    Id = Guid.NewGuid(),
                    AdminId = command.AdminId,
                    Action = AdminActionType.DisputeDecided,
                    DisputeId = d.Id,
                    MatchId = d.MatchId,
                    Decision = decision,
                    Reason = command.Reason,
                    At = now,
                }));
                return Result.Success();
            }, cancellationToken);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{DisputeRoutes.AdminOne}/decide", async (
                    Guid id, Request request, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                {
                    var command = new Command(user.UserId, id, request.Decision, ReasonRules.Clean(request.Reason));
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
