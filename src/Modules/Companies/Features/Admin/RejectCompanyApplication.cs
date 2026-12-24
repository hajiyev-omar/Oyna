using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Common.Validation;
using Companies.Data;
using Companies.Domain;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Companies.Features.Admin;

/// <summary>POST /admin/company-applications/{id}/reject: the applicant sees the reason and the text on H-02.</summary>
internal static class RejectCompanyApplication
{
    internal sealed record Request(
        [property: AllowedValues("Company", "Documents", "Domain", "Contact", "Other")] string Reason,
        [property: Description("Shown to the applicant as is")] string Message);

    internal sealed record Command(Guid AdminId, Guid ApplicationId, string Reason, string Message) : ICommand;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.Reason).Must(r => Enum.GetNames<RejectReason>().Contains(r))
                .WithMessage($"The reason is one of: {string.Join(", ", Enum.GetNames<RejectReason>())}.");
            RuleFor(c => c.Message).ValidReason();
        }
    }

    internal sealed class Handler(CompaniesDbContext db, TimeProvider clock) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var application = await ApplicationLock.ByIdAsync(db, command.ApplicationId, cancellationToken);
            if (application is null or { Status: ApplicationStatus.Draft })
            {
                return CompaniesErrors.ApplicationNotFound;
            }

            if (application.Status != ApplicationStatus.Submitted)
            {
                return CompaniesErrors.ApplicationNotSubmitted;
            }

            var now = clock.GetUtcNow();
            application.Reject(command.AdminId, Enum.Parse<RejectReason>(command.Reason), command.Message, now);
            db.AdminActions.Add(new AdminAction
            {
                Id = Guid.NewGuid(),
                AdminId = command.AdminId,
                Action = AdminActionType.ApplicationRejected,
                ApplicationId = application.Id,
                Reason = $"{command.Reason}: {command.Message}",
                At = now,
            });
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost("admin/company-applications/{id:guid}/reject", async (
                    Guid id,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(user.UserId, id, request.Reason, ReasonRules.Clean(request.Message));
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
