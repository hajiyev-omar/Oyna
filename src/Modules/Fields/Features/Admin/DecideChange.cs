using System.ComponentModel;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Common.Validation;
using Fields.Contracts;
using Fields.Data;
using Fields.Domain;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;
using Wolverine.EntityFrameworkCore;

namespace Fields.Features.Admin;

/// <summary>
/// POST /admin/complex-changes/{id}/approve and /reject: the whole change. The owner and all admins take the lock of the complex, so the
/// first one decides; a change that the owner has replaced meanwhile cannot be approved unseen.
/// </summary>
internal static class DecideChange
{
    internal sealed record RejectRequest([property: Description("Shown to the owner as is")] string? Reason);

    /// <param name="Reason">Null approves.</param>
    internal sealed record Command(Guid AdminId, Guid ChangeId, string? Reason) : ICommand;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator() => RuleFor(c => c.Reason!).ValidReason().When(c => c.Reason is not null);
    }

    internal sealed class Handler(
        FieldsDbContext db, IDbContextOutbox<FieldsDbContext> outbox, PhotoFiles files, TimeProvider clock) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            var complexId = await db.ComplexChanges.Where(c => c.Id == command.ChangeId)
                .Select(c => (Guid?)c.ComplexId).SingleOrDefaultAsync(cancellationToken);
            if (complexId is null)
            {
                return FieldsErrors.ChangeNotFound;
            }

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var complex = (await ComplexLock.ByIdAsync(db, complexId.Value, cancellationToken))!;
            var change = await db.ComplexChanges.SingleAsync(c => c.Id == command.ChangeId, cancellationToken);
            if (change.Status != ChangeStatus.Waiting)
            {
                return FieldsErrors.ChangeNotWaiting;
            }

            var now = clock.GetUtcNow();
            IReadOnlyList<string> unused = [];
            if (command.Reason is { } reason)
            {
                change.Reject(command.AdminId, reason, now);
                complex.SettingsSaved();   // a form that was opened before does not know the answer
            }
            else
            {
                unused = await ApplyAsync(complex, change.New, cancellationToken);
                change.Approve(command.AdminId, now);
                foreach (var fieldId in await db.Fields.Where(f => f.ComplexId == complex.Id).Select(f => f.Id).ToListAsync(cancellationToken))
                {
                    await outbox.PublishAsync(new FieldDetailsChangedV1(Guid.NewGuid(), now, complex.SettingsVersion, complex.Id, fieldId));
                }
            }

            db.AdminActions.Add(new AdminAction
            {
                Id = Guid.NewGuid(),
                AdminId = command.AdminId,
                Action = command.Reason is null ? AdminActionType.ChangeApproved : AdminActionType.ChangeRejected,
                ComplexId = complex.Id,
                ChangeId = change.Id,
                Reason = command.Reason,
                At = now,
            });
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            await outbox.FlushOutgoingMessagesAsync();
            await files.RemoveAsync(unused);
            return Result.Success();
        }

        /// <summary>The keys of the photos that players do not see any more.</summary>
        private async Task<IReadOnlyList<string>> ApplyAsync(Complex complex, ComplexLook look, CancellationToken cancellationToken)
        {
            await db.Entry(complex).Collection(c => c.Photos).LoadAsync(cancellationToken);
            var uploads = await db.PhotoUploads.Where(p => p.ComplexId == complex.Id && look.PhotoIds.Contains(p.Id)).ToListAsync(cancellationToken);
            var removed = complex.Photos.Where(p => !look.PhotoIds.Contains(p.Id)).ToList();

            db.PhotoUploads.RemoveRange(uploads);
            db.ComplexPhotos.RemoveRange(removed);
            db.ComplexPhotos.AddRange(uploads.Select(u => new ComplexPhoto
            {
                Id = u.Id, ComplexId = complex.Id, Position = look.PhotoIds.IndexOf(u.Id), StorageKey = u.StorageKey, ContentType = u.ContentType,
            }));
            foreach (var photo in complex.Photos.Except(removed))
            {
                photo.Position = look.PhotoIds.IndexOf(photo.Id);
            }

            complex.Show(look);
            return [.. removed.Select(p => p.StorageKey)];
        }
    }

    private static int IndexOf(this IReadOnlyList<Guid> ids, Guid id) => ids.Index().First(i => i.Item == id).Index;

    private static RouteHandlerBuilder ForDecisions(this RouteHandlerBuilder route) =>
        route.ForAdmins()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

    internal sealed class ApproveEndpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{ChangeRoutes.One}/approve", async (
                    Guid id, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, id, Reason: null), cancellationToken);
                    return result.Match(() => Results.NoContent(), CustomResults.Problem);
                })
                .ForDecisions();
    }

    internal sealed class RejectEndpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{ChangeRoutes.One}/reject", async (
                    Guid id, RejectRequest request, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                {
                    var command = new Command(user.UserId, id, ReasonRules.Clean(request.Reason));
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(() => Results.NoContent(), CustomResults.Problem);
                })
                .ForDecisions()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
