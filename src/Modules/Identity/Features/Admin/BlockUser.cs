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

/// <summary>POST /admin/users/{id}/block: blocks for some days or for good and ends every session.</summary>
internal static class BlockUser
{
    private const int MaxDays = 3650;

    /// <summary>No days: permanent.</summary>
    internal sealed record Request(string Reason, int? Days = null);

    internal sealed record Command(Guid UserId, int? Days, string Reason) : ICommand;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.Days).InclusiveBetween(1, MaxDays);
            RuleFor(c => c.Reason).ValidReason();
        }
    }

    internal sealed class Handler(AdminActions actions) : ICommandHandler<Command>
    {
        public Task<Result> Handle(Command command, CancellationToken cancellationToken) =>
            actions.RunAsync(command.UserId, command.Reason, async (user, now) =>
            {
                if (user.Id == actions.AdminId)
                {
                    return IdentityErrors.CannotBlockSelf;
                }

                DateTimeOffset? until = command.Days is { } days ? now.AddDays(days) : null;
                user.Block(command.Reason, until, now);
                await actions.RevokeSessionsAsync(user.Id, now, cancellationToken);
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
                    var command = new Command(id, request.Days, ReasonRules.Clean(request.Reason));
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(() => Results.NoContent(), CustomResults.Problem);
                })
                .ForAdminAction()
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
