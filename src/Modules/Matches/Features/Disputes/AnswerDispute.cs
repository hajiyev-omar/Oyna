using System.ComponentModel.DataAnnotations;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Common.Validation;
using Matches.Data;
using Matches.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Matches.Features.Disputes;

/// <summary>POST /disputes/{id}/answer: what a player says when the moderator asks. One answer, for those who entered.</summary>
internal static class AnswerDispute
{
    internal sealed record Request(
        [property: AllowedValues("ScoreA", "ScoreB", "SamePerson", "OtherPerson", "DontKnow")] string Answer);

    internal sealed record Command(Guid UserId, Guid DisputeId, string Answer) : ICommand;

    internal sealed class Handler(ResultStore results, TimeProvider clock) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken) =>
            ExactEnum.Parse<DisputeAnswerValue>(command.Answer) is { } answer
                ? await results.ChangeDisputeAsync(
                    command.DisputeId,
                    (sheet, dispute) => sheet.Answer(dispute, command.UserId, answer, clock.GetUtcNow()),
                    cancellationToken)
                : MatchesErrors.WrongAnswer;
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{DisputeRoutes.One}/answer", async (
                    Guid id, Request request, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id, request.Answer), cancellationToken);
                    return result.Match(() => Results.NoContent(), CustomResults.Problem);
                })
                .ForParties()
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
