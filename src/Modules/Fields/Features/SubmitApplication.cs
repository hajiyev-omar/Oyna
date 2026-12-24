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

/// <summary>POST /field-applications/mine/submit: accepts the contract (step 4 of O-02) and sends to review.</summary>
internal static class SubmitApplication
{
    internal sealed record Request(bool ContractAccepted);

    internal sealed record Command(Guid UserId, bool ContractAccepted) : ICommand<ApplicationDto>;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator() =>
            RuleFor(c => c.ContractAccepted).Equal(true).WithMessage("The contract must be accepted.");
    }

    internal sealed class Handler(FieldsDbContext db, TimeProvider clock) : ICommandHandler<Command, ApplicationDto>
    {
        public async Task<Result<ApplicationDto>> Handle(Command command, CancellationToken cancellationToken)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var application = await ApplicationLock.LatestOfAsync(db, command.UserId, cancellationToken);
            if (application is null)
            {
                return FieldsErrors.ApplicationNotFound;
            }

            if (!application.IsEditable)
            {
                return FieldsErrors.ApplicationLocked;
            }

            var kinds = await db.ApplicationFiles
                .Where(f => f.ApplicationId == application.Id)
                .Select(f => f.Kind)
                .Distinct()
                .ToListAsync(cancellationToken);
            var missing = application.Form.Missing()
                .Concat(ApplicationFile.Documents.Where(d => !kinds.Contains(d)).Select(d => d.ToString()))
                .Concat(kinds.Contains(FileKind.Photo) ? [] : ["photos"])
                .ToList();
            if (missing.Count > 0)
            {
                return FieldsErrors.ApplicationIncomplete(missing);
            }

            application.Submit(clock.GetUtcNow());
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return await ApplicationDto.LoadAsync(db, application, cancellationToken);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{FieldRoutes.Mine}/submit", async (
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, ApplicationDto> handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.UserId, request.ContractAccepted), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForApplicants()
                .Produces<ApplicationDto>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
