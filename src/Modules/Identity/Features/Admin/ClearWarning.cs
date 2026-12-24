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

/// <summary>POST /admin/users/{id}/clear-warning: takes the warning off.</summary>
internal static class ClearWarning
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
            actions.RunAsync(command.UserId, command.Reason, (user, now) =>
            {
                if (user.WarnedAt is null)
                {
                    return Task.FromResult<Result<AdminEntry>>(AdminEntry.Nothing);
                }

                user.ClearWarning();
                return Task.FromResult<Result<AdminEntry>>(new AdminEntry(AdminActionType.WarningCleared));
            }, cancellationToken);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{AdminRoutes.Users}/{{id:guid}}/clear-warning", async (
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
