using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Companies.Contracts;
using Companies.Data;
using Companies.Data.Configurations;
using Companies.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;
using Wolverine.EntityFrameworkCore;

namespace Companies.Features.Admin;

/// <summary>
/// POST /admin/company-applications/{id}/approve: the company, its HR, the log line and the event for Identity (role
/// CompanyHr) in one transaction.
/// </summary>
internal static class ApproveCompanyApplication
{
    internal sealed record Command(Guid AdminId, Guid ApplicationId) : ICommand;

    internal sealed class Handler(
        CompaniesDbContext db, IDbContextOutbox<CompaniesDbContext> outbox, TimeProvider clock) : ICommandHandler<Command>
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
            var company = Company.Create(Guid.NewGuid(), application, now);
            db.Companies.Add(company);
            db.CompanyHr.Add(new CompanyHr { UserId = application.ApplicantId, CompanyId = company.Id, AddedAt = now });

            application.Approve(command.AdminId, company.Id, now);
            db.AdminActions.Add(new AdminAction
            {
                Id = Guid.NewGuid(),
                AdminId = command.AdminId,
                Action = AdminActionType.ApplicationApproved,
                ApplicationId = application.Id,
                CompanyId = company.Id,
                At = now,
            });

            // Another application with the same VÖEN or domain has its own row lock: only the unique indexes stop it.
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation(CompanyConfiguration.OneVoen))
            {
                return CompaniesErrors.VoenTaken;
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation(CompanyConfiguration.OneDomain))
            {
                return CompaniesErrors.DomainTaken;
            }

            await outbox.PublishAsync(new CompanyApplicationApprovedV1(
                Guid.NewGuid(), now, application.Version, application.Id, application.Number,
                application.ApplicantId, company.Id, command.AdminId));
            await transaction.CommitAsync(cancellationToken);
            await outbox.FlushOutgoingMessagesAsync();
            return Result.Success();
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost("admin/company-applications/{id:guid}/approve", async (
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
