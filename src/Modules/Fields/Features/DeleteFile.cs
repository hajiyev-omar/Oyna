using System.ComponentModel;
using System.Linq.Expressions;
using Common.Endpoints;
using Common.Files;
using Common.Identity;
using Common.Messaging;
using Fields.Data;
using Fields.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SharedKernel;

namespace Fields.Features;

/// <summary>DELETE of a document by its kind or of a photo by its id. Nothing to delete is fine.</summary>
internal static partial class DeleteFile
{
    /// <param name="Document">Null for a photo.</param>
    internal sealed record Command(Guid UserId, FileKind? Document, Guid? PhotoId) : ICommand;

    internal sealed partial class Handler(
        FieldsDbContext db, IFileStorage storage, TimeProvider clock, ILogger<Handler> logger) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            string key;
            await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
            {
                var application = await ApplicationLock.LatestOfAsync(db, command.UserId, cancellationToken);
                if (application is null)
                {
                    return FieldsErrors.ApplicationNotFound;
                }

                if (!application.IsEditable)
                {
                    return FieldsErrors.ApplicationLocked;
                }

                Expression<Func<ApplicationFile, bool>> target = command.Document is { } kind
                    ? f => f.Kind == kind
                    : f => f.Kind == FileKind.Photo && f.Id == command.PhotoId;
                var file = await db.ApplicationFiles
                    .Where(f => f.ApplicationId == application.Id)
                    .SingleOrDefaultAsync(target, cancellationToken);
                if (file is null)
                {
                    return Result.Success();
                }

                key = file.StorageKey;
                db.ApplicationFiles.Remove(file);
                application.Touch(clock.GetUtcNow());
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            // After the commit: a row must never point to a file that is gone.
            try
            {
                await storage.DeleteAsync(key, CancellationToken.None);
            }
            catch (Exception ex)
            {
                LogOrphan(logger, ex, key);
            }

            return Result.Success();
        }

        [LoggerMessage(Level = LogLevel.Warning, Message = "The file {Key} is not used any more but could not be removed")]
        private static partial void LogOrphan(ILogger logger, Exception exception, string key);
    }

    private static RouteHandlerBuilder ForDeletes(this RouteHandlerBuilder route) =>
        route.ForApplicants()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

    internal sealed class DocumentEndpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapDelete($"{FieldRoutes.Mine}/documents/{{kind}}", async (
                    [Description("Registration, DirectorId or Lease")] string kind,
                    IUserContext user,
                    ICommandHandler<Command> handler,
                    CancellationToken cancellationToken) =>
                {
                    if (DocumentKinds.Parse(kind) is not { } document)
                    {
                        return CustomResults.Problem(Result.Failure(DocumentKinds.Unknown));
                    }

                    var result = await handler.Handle(new Command(user.UserId, document, PhotoId: null), cancellationToken);
                    return result.Match(() => Results.NoContent(), CustomResults.Problem);
                })
                .ForDeletes()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }

    internal sealed class PhotoEndpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapDelete($"{FieldRoutes.Mine}/photos/{{fileId:guid}}", async (
                    Guid fileId, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, Document: null, fileId), cancellationToken);
                    return result.Match(() => Results.NoContent(), CustomResults.Problem);
                })
                .ForDeletes();
    }
}
