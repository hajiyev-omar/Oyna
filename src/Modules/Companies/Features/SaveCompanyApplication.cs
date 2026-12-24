using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Companies.Data;
using Companies.Domain;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Companies.Features;

/// <summary>PUT /company-applications/mine: saves the draft. Empty parts are fine, wrong ones are not.</summary>
internal static class SaveCompanyApplication
{
    internal sealed record Command(Guid UserId, CompanyForm Form) : ICommand<CompanyApplicationDto>;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.Form.CompanyName).MaximumLength(200).OverridePropertyName("CompanyName");
            RuleFor(c => c.Form.Voen).Matches("^[0-9]{10}$").WithMessage("The VÖEN is 10 digits.").OverridePropertyName("Voen");
            RuleFor(c => c.Form.EmailDomain)
                .Must(d => d is null || EmailDomain.IsValid(d))
                .WithMessage("The domain looks like company.az, without @.")
                .Must(d => d is null || !EmailDomain.IsPublicMail(d))
                .WithMessage("A public mail service is not a company domain.")
                .OverridePropertyName("EmailDomain");
            RuleFor(c => c.Form.ContactName).MaximumLength(200).OverridePropertyName("ContactName");
            RuleFor(c => c.Form.ContactPhone).Matches(@"^\+994[0-9]{9}$")
                .WithMessage("The phone is +994 and 9 digits.").OverridePropertyName("ContactPhone");
            RuleFor(c => c.Form.ContactEmail).EmailAddress().MaximumLength(254).OverridePropertyName("ContactEmail");
        }
    }

    internal sealed class Handler(CompaniesDbContext db, TimeProvider clock) : ICommandHandler<Command, CompanyApplicationDto>
    {
        public async Task<Result<CompanyApplicationDto>> Handle(Command command, CancellationToken cancellationToken)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            // Two first saves of one user must not start two drafts; ux_applications_applicant is the guarantee.
            await db.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtext({"company-application:" + command.UserId}))", cancellationToken);
            var now = clock.GetUtcNow();

            var application = await ApplicationLock.OfUserAsync(db, command.UserId, cancellationToken);
            if (application is null)
            {
                application = CompanyApplication.Start(Guid.NewGuid(), command.UserId, command.Form, now);
                db.Applications.Add(application);
            }
            else if (application.IsEditable)
            {
                application.Save(command.Form, now);
            }
            else
            {
                return CompaniesErrors.ApplicationLocked;
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return await CompanyApplicationDto.LoadAsync(db, application, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPut(CompanyRoutes.Mine, async (
                    CompanyForm form,
                    IUserContext user,
                    ICommandHandler<Command, CompanyApplicationDto> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, form.Cleaned()), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForApplicants()
                .Produces<CompanyApplicationDto>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
