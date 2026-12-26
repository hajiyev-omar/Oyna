using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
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

/// <summary>POST /admin/users/{id}/phone: changes the number by hand and ends every session.</summary>
internal static class ChangePhone
{
    internal sealed record Request(
        [property: RegularExpression(Domain.Phone.Pattern), Description("+994 and 9 digits")] string Phone,
        string Reason);

    internal sealed record Command(Guid UserId, string Phone, string Reason) : ICommand;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.Phone).Must(Phone.IsValid).WithMessage("The phone must be +994 followed by 9 digits.");
            RuleFor(c => c.Reason).ValidReason();
        }
    }

    internal sealed class Handler(AdminActions actions, UserBlocks blocks, IdentityDbContext db) : ICommandHandler<Command>
    {
        public Task<Result> Handle(Command command, CancellationToken cancellationToken) =>
            actions.RunAsync(command.UserId, command.Reason, async (user, now) =>
            {
                if (user.Phone == command.Phone)
                {
                    return AdminEntry.Nothing;
                }

                // Under the number's lock a first sign-in cannot take it in parallel; ux_users_phone is the guarantee.
                if (await db.Users.AnyAsync(u => u.Phone == command.Phone, cancellationToken))
                {
                    return IdentityErrors.PhoneTaken;
                }

                db.PhoneChanges.Add(new PhoneChange
                {
                    Id = Guid.NewGuid(),
                    UserId = user.Id,
                    OldPhone = user.Phone,
                    NewPhone = command.Phone,
                    ChangedAt = now,
                });
                await actions.CloseCodesAsync(user.Phone, now, cancellationToken);
                await actions.CloseCodesAsync(command.Phone, now, cancellationToken);
                await blocks.RevokeSessionsAsync(user.Id, now, cancellationToken);
                user.ChangePhone(command.Phone);
                return new AdminEntry(AdminActionType.PhoneChanged);
            }, cancellationToken, command.Phone);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{AdminRoutes.Users}/{{id:guid}}/phone", async (
                    Guid id,
                    Request request,
                    ICommandHandler<Command> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(id, request.Phone, ReasonRules.Clean(request.Reason));
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(() => Results.NoContent(), CustomResults.Problem);
                })
                .ForAdminAction()
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
