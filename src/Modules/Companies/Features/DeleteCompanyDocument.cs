using System.ComponentModel;
using Common.Endpoints;
using Common.Files;
using Common.Identity;
using Common.Messaging;
using Companies.Data;
using Companies.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SharedKernel;

namespace Companies.Features;

/// <summary>DELETE /company-applications/mine/documents/{kind}. Nothing to delete is fine.</summary>
internal static partial class DeleteCompanyDocument
{
    internal sealed record Command(Guid UserId, FileKind Kind) : ICommand;

    internal sealed partial class Handler(
        CompaniesDbContext db, IFileStorage storage, TimeProvider clock, ILogger<Handler> logger) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            string key;
            await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
            {
                var application = await ApplicationLock.OfUserAsync(db, command.UserId, cancellationToken);
                if (application is null)
                {
                    return CompaniesErrors.ApplicationNotFound;
                }

                if (!application.IsEditable)
                {
                    return CompaniesErrors.ApplicationLocked;
                }

                var file = await db.ApplicationFiles.SingleOrDefaultAsync(
                    f => f.ApplicationId == application.Id && f.Kind == command.Kind, cancellationToken);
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

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapDelete($"{CompanyRoutes.Mine}/documents/{{kind}}", async (
                    [Description("Registration")] string kind,
                    IUserContext user,
                    ICommandHandler<Command> handler,
                    CancellationToken cancellationToken) =>
                {
                    if (DocumentKinds.Parse(kind) is not { } document)
                    {
                        return CustomResults.Problem(Result.Failure(DocumentKinds.Unknown));
                    }

                    var result = await handler.Handle(new Command(user.UserId, document), cancellationToken);
                    return result.Match(() => Results.NoContent(), CustomResults.Problem);
                })
                .ForApplicants()
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
