using System.ComponentModel;
using Common.Endpoints;
using Common.Identity;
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

/// <summary>POST /admin/users/{id}/roles/{role}/revoke: the session stays, the next refresh brings the new roles.</summary>
internal static class RevokeRole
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
            actions.RunAsync(command.UserId, command.Reason, async (user, now) =>
            {
                if (command.Role == Roles.Player)
                {
                    return IdentityErrors.PlayerRoleRequired;
                }

                var role = await db.UserRoles.SingleOrDefaultAsync(
                    r => r.UserId == user.Id && r.Role == command.Role, cancellationToken);
                if (role is null)
                {
                    return AdminEntry.Nothing;
                }

                if (command.Role == Roles.Admin
                    && !await actions.ActiveAdmins(now).AnyAsync(u => u.Id != user.Id, cancellationToken))
                {
                    return IdentityErrors.LastAdmin;
                }

                db.UserRoles.Remove(role);
                user.EndAccessTokens();
                return new AdminEntry(AdminActionType.RoleRevoked, command.Role);
            }, cancellationToken);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{AdminRoutes.Users}/{{id:guid}}/roles/{{role}}/revoke", async (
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
                .ForAdminAction()
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
