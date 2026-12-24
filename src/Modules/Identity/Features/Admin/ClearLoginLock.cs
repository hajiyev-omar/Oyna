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

/// <summary>POST /admin/users/{id}/clear-login-lock: resets the hourly code limits of the number.</summary>
internal static class ClearLoginLock
{
    internal sealed record Command(Guid UserId, string Reason) : ICommand;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.Reason).ValidReason();
        }
    }

    internal sealed class Handler(AdminActions actions) : ICommandHandler<Command>
    {
        public Task<Result> Handle(Command command, CancellationToken cancellationToken) =>
            actions.RunAsync(command.UserId, command.Reason, async (user, now) =>
            {
                user.ClearLoginLock(now);
                // Its wrong guesses are no longer counted, so the open code must not take more of them.
                await actions.CloseCodesAsync(user.Phone, now, cancellationToken);
                return new AdminEntry(AdminActionType.LoginLockCleared);
            }, cancellationToken);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{AdminRoutes.Users}/{{id:guid}}/clear-login-lock", async (
                    Guid id,
                    ReasonRequest request,
                    ICommandHandler<Command> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(id, ReasonRules.Clean(request.Reason));
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(() => Results.NoContent(), CustomResults.Problem);
                })
                .ForAdminAction();
    }
}
