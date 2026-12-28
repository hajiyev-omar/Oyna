using Common.Endpoints;
using Common.Messaging;
using Common.Validation;
using FluentValidation;
using Identity.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Identity.Features.Admin;

/// <summary>
/// POST /admin/users/{id}/block: blocks for some days or for good and ends every session. The admin chooses whether the player
/// keeps the places in matches that start before the block ends.
/// </summary>
internal static class BlockUser
{
    private const int MaxDays = 3650;

    internal enum MatchChoice
    {
        Remove,

        /// <summary>The player can come, and staff can let them in.</summary>
        Keep,
    }

    /// <summary>No days: permanent.</summary>
    internal sealed record Request(string Reason, int? Days = null, string Matches = nameof(MatchChoice.Remove));

    internal sealed record Command(Guid UserId, int? Days, string Reason, MatchChoice? Matches) : ICommand;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.Days).InclusiveBetween(1, MaxDays);
            RuleFor(c => c.Reason).ValidReason();
            RuleFor(c => c.Matches).NotNull().WithMessage("Matches is Remove or Keep.");
        }
    }

    internal sealed class Handler(AdminActions actions, UserBlocks blocks) : ICommandHandler<Command>
    {
        public Task<Result> Handle(Command command, CancellationToken cancellationToken) =>
            actions.RunAsync(command.UserId, command.Reason, async (user, now) =>
            {
                if (user.Id == actions.AdminId)
                {
                    return IdentityErrors.CannotBlockSelf;
                }

                DateTimeOffset? until = command.Days is { } days ? now.AddDays(days) : null;
                await blocks.BlockAsync(
                    user, command.Reason, until, command.Matches == MatchChoice.Remove, now, cancellationToken);
                return new AdminEntry(AdminActionType.Blocked, BlockedUntil: until);
            }, cancellationToken);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{AdminRoutes.Users}/{{id:guid}}/block", async (
                    Guid id,
                    Request request,
                    ICommandHandler<Command> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(
                        id, request.Days, ReasonRules.Clean(request.Reason), ExactEnum.Parse<MatchChoice>(request.Matches));
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(() => Results.NoContent(), CustomResults.Problem);
                })
                .ForAdminAction()
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
