using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Fields.Data;
using Fields.Domain;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Fields.Features;

/// <summary>PUT /field-applications/mine: saves the draft. Empty parts are fine, wrong ones are not.</summary>
internal static class SaveApplication
{
    internal sealed record Command(Guid UserId, ApplicationForm Form) : ICommand<ApplicationDto>;

    internal sealed class Validator : AbstractValidator<Command>
    {
        private const int MaxFields = 20;

        public Validator()
        {
            RuleFor(c => c.Form.CompanyName).MaximumLength(200).OverridePropertyName("CompanyName");
            RuleFor(c => c.Form.Voen).Matches("^[0-9]{10}$").WithMessage("The VÖEN is 10 digits.").OverridePropertyName("Voen");
            RuleFor(c => c.Form.DirectorName).MaximumLength(200).OverridePropertyName("DirectorName");
            RuleFor(c => c.Form.ComplexName).MaximumLength(100).OverridePropertyName("ComplexName");
            RuleFor(c => c.Form.Address).MaximumLength(300).OverridePropertyName("Address");
            RuleFor(c => c.Form.District).MaximumLength(60).OverridePropertyName("District");

            RuleFor(c => c.Form.Latitude).InclusiveBetween(38, 42).OverridePropertyName("Latitude");
            RuleFor(c => c.Form.Longitude).InclusiveBetween(44, 51.5).OverridePropertyName("Longitude");
            RuleFor(c => c.Form.Longitude)
                .Must((c, longitude) => longitude is null == c.Form.Latitude is null)
                .WithMessage("Send latitude and longitude together.")
                .OverridePropertyName("Longitude");

            RuleFor(c => c.Form.Amenities)
                .Must(a => a is null || (a.All(FieldValues.Amenities.Contains) && a.Distinct().Count() == a.Count))
                .WithMessage($"Amenities, each once: {string.Join(", ", FieldValues.Amenities)}.")
                .OverridePropertyName("Amenities");

            RuleFor(c => c.Form.OpensAt)
                .Must(t => t is null || LocalHours.Parse(t) is < LocalHours.Day)
                .WithMessage("The opening time is HH:mm on the half hour.")
                .OverridePropertyName("OpensAt");
            RuleFor(c => c.Form.ClosesAt)
                .Must((c, closes) => c.Form.OpensAt is null ? closes is null : LocalHours.ParseRange(c.Form.OpensAt, closes) is not null)
                .WithMessage("The closing time is HH:mm on the half hour, after the opening time or up to 06:00 of the next day.")
                .OverridePropertyName("ClosesAt");

            RuleFor(c => c.Form.Fields)
                .Must(f => f is null || f.Count <= MaxFields)
                .WithMessage($"At most {MaxFields} fields.")
                .OverridePropertyName("Fields");
            RuleForEach(c => c.Form.Fields).ChildRules(field =>
            {
                field.RuleFor(f => f.Name).NotEmpty().MaximumLength(60);
                field.RuleFor(f => f.Format).Must(f => FieldValues.Formats.Contains(f))
                    .WithMessage($"The format is one of: {string.Join(", ", FieldValues.Formats)}.");
                field.RuleFor(f => f.Surface).Must(s => FieldValues.Surfaces.Contains(s))
                    .WithMessage($"The surface is one of: {string.Join(", ", FieldValues.Surfaces)}.");
                field.RuleFor(f => f.LengthMeters).InclusiveBetween(10, 150);
                field.RuleFor(f => f.WidthMeters).InclusiveBetween(10, 150);
                field.RuleFor(f => f.PricePerHourMinor).Must(p => p is >= 100 and <= 100_000 && p % 100 == 0)
                    .WithMessage("The price is 1 to 1000 whole AZN, in qəpik.");
            }).OverridePropertyName("Fields");
        }
    }

    internal sealed class Handler(FieldsDbContext db, TimeProvider clock) : ICommandHandler<Command, ApplicationDto>
    {
        public async Task<Result<ApplicationDto>> Handle(Command command, CancellationToken cancellationToken)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            // Two first saves of one user (autosave) must not start two drafts; ux_applications_one_open is the guarantee.
            await db.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtext({"field-application:" + command.UserId}))", cancellationToken);
            var now = clock.GetUtcNow();

            var application = await ApplicationLock.LatestOfAsync(db, command.UserId, cancellationToken);
            if (application is null or { Status: ApplicationStatus.Approved })
            {
                application = FieldApplication.Start(Guid.NewGuid(), command.UserId, command.Form, now);
                db.Applications.Add(application);
            }
            else if (application.IsEditable)
            {
                application.Save(command.Form, now);
            }
            else
            {
                return FieldsErrors.ApplicationLocked;
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return await ApplicationDto.LoadAsync(db, application, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPut(FieldRoutes.Mine, async (
                    ApplicationForm form,
                    IUserContext user,
                    ICommandHandler<Command, ApplicationDto> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, form.Cleaned()), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForApplicants()
                .Produces<ApplicationDto>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
