using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Contracts;
using Fields.Data;
using Fields.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;
using Wolverine.EntityFrameworkCore;

namespace Fields.Features.Admin;

/// <summary>
/// POST /admin/field-applications/{id}/approve: the complex, the log line and the event for Identity (role Owner) in one
/// transaction.
/// </summary>
internal static class ApproveApplication
{
    internal sealed record Command(Guid AdminId, Guid ApplicationId) : ICommand;

    internal sealed class Handler(
        FieldsDbContext db, IDbContextOutbox<FieldsDbContext> outbox, TimeProvider clock) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var application = await ApplicationLock.ByIdAsync(db, command.ApplicationId, cancellationToken);
            if (application is null or { Status: ApplicationStatus.Draft })
            {
                return FieldsErrors.ApplicationNotFound;
            }

            if (application.Status != ApplicationStatus.Submitted)
            {
                return FieldsErrors.ApplicationNotSubmitted;
            }

            var now = clock.GetUtcNow();
            var complex = Complex.Create(Guid.NewGuid(), application.ApplicantId, application.Id, application.Form, now);
            var photos = await db.ApplicationFiles
                .Where(f => f.ApplicationId == application.Id && f.Kind == FileKind.Photo)
                .OrderBy(f => f.UploadedAt).ThenBy(f => f.Id)
                .ToListAsync(cancellationToken);
            photos.ForEach(complex.AddPhoto);
            db.Complexes.Add(complex);

            application.Approve(command.AdminId, complex.Id, now);
            db.AdminActions.Add(new AdminAction
            {
                Id = Guid.NewGuid(),
                AdminId = command.AdminId,
                Action = AdminActionType.ApplicationApproved,
                ApplicationId = application.Id,
                ComplexId = complex.Id,
                At = now,
            });
            await db.SaveChangesAsync(cancellationToken);

            await outbox.PublishAsync(new FieldApplicationApprovedV1(
                Guid.NewGuid(), now, application.Version, application.Id, application.Number,
                application.ApplicantId, complex.Id, command.AdminId));
            await transaction.CommitAsync(cancellationToken);
            await outbox.FlushOutgoingMessagesAsync();
            return Result.Success();
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost("admin/field-applications/{id:guid}/approve", async (
                    Guid id, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id), cancellationToken);
                    return result.Match(() => Results.NoContent(), CustomResults.Problem);
                })
                .ForAdmins()
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
