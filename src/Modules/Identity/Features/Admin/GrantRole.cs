using System.ComponentModel;
using Common.Endpoints;
using Common.Messaging;
using Common.Validation;
using FluentValidation;
using Identity.Data;
using Identity.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Identity.Features.Admin;

/// <summary>POST /admin/users/{id}/roles/{role}/grant: the session stays, the next refresh brings the new roles.</summary>
internal static class GrantRole
{
    internal sealed record Command(Guid UserId, string Role, string Reason) : ICommand;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.Role).ValidRole();
            RuleFor(c => c.Reason).ValidReason();
        }
    }

    internal sealed class Handler(AdminActions actions, IdentityDbContext db) : ICommandHandler<Command>
    {
        public Task<Result> Handle(Command command, CancellationToken cancellationToken) =>
            actions.RunAsync(command.UserId, command.Reason, async (user, _) =>
            {
                if (await db.UserRoles.AnyAsync(r => r.UserId == user.Id && r.Role == command.Role, cancellationToken))
                {
                    return AdminEntry.Nothing;
                }

                db.UserRoles.Add(new UserRole { UserId = user.Id, Role = command.Role });
                user.EndAccessTokens();
                return new AdminEntry(AdminActionType.RoleGranted, command.Role);
            }, cancellationToken);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{AdminRoutes.Users}/{{id:guid}}/roles/{{role}}/grant", async (
                    Guid id,
                    [Description("Player, Owner, Staff, CompanyHr or Admin")] string role,
                    ReasonRequest request,
                    ICommandHandler<Command> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(id, role, ReasonRules.Clean(request.Reason));
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(() => Results.NoContent(), CustomResults.Problem);
                })
                .ForAdminAction();
    }
}
