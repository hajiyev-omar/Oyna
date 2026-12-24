using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Companies.Data;
using Companies.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Companies.Features;

/// <summary>POST /company-applications/mine/submit: sends to review.</summary>
internal static class SubmitCompanyApplication
{
    internal sealed record Command(Guid UserId) : ICommand<CompanyApplicationDto>;

    internal sealed class Handler(CompaniesDbContext db, TimeProvider clock) : ICommandHandler<Command, CompanyApplicationDto>
    {
        public async Task<Result<CompanyApplicationDto>> Handle(Command command, CancellationToken cancellationToken)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var application = await ApplicationLock.OfUserAsync(db, command.UserId, cancellationToken);
            if (application is null)
            {
                return CompaniesErrors.ApplicationNotFound;
            }

            if (!application.IsEditable)
            {
                return CompaniesErrors.ApplicationLocked;
            }

            var hasDocument = await db.ApplicationFiles.AnyAsync(
                f => f.ApplicationId == application.Id && f.Kind == FileKind.Registration, cancellationToken);
            var missing = application.Form.Missing()
                .Concat(hasDocument ? [] : [nameof(FileKind.Registration)])
                .ToList();
            if (missing.Count > 0)
            {
                return CompaniesErrors.ApplicationIncomplete(missing);
            }

            // An early answer for H-01. A company approved after this is caught by the unique indexes at the approval.
            var (voen, domain) = (application.Form.Voen, application.Form.EmailDomain);
            if (await db.Companies.AnyAsync(c => c.Voen == voen, cancellationToken))
            {
                return CompaniesErrors.VoenTaken;
            }

            if (await db.Companies.AnyAsync(c => c.EmailDomain == domain, cancellationToken))
            {
                return CompaniesErrors.DomainTaken;
            }

            application.Submit(clock.GetUtcNow());
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return await CompanyApplicationDto.LoadAsync(db, application, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{CompanyRoutes.Mine}/submit", async (
                    IUserContext user,
                    ICommandHandler<Command, CompanyApplicationDto> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForApplicants()
                .Produces<CompanyApplicationDto>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
