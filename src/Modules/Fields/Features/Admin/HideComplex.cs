using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Common.Validation;
using Fields.Data;
using Fields.Domain;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Fields.Features.Admin;

/// <summary>POST /admin/complexes/{id}/hide: players no longer see or book its fields; bookings that exist stay.</summary>
internal static class HideComplex
{
    private const int MaxDays = 3650;

    /// <summary>No days: until an admin shows it.</summary>
    internal sealed record Request(string Reason, int? Days = null);

    internal sealed record Command(Guid AdminId, Guid ComplexId, string Reason, int? Days) : ICommand;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.Reason).ValidReason();
            RuleFor(c => c.Days).InclusiveBetween(1, MaxDays);
        }
    }

    internal sealed class Handler(FieldsDbContext db, TimeProvider clock) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var complex = await ComplexLock.ByIdAsync(db, command.ComplexId, cancellationToken);
            if (complex is null)
            {
                return FieldsErrors.ComplexNotFound;
            }

            var now = clock.GetUtcNow();
            DateTimeOffset? until = command.Days is { } days ? now.AddDays(days) : null;
            complex.Hide(command.Reason, until, now);
            db.AdminActions.Add(new AdminAction
            {
                Id = Guid.NewGuid(),
                AdminId = command.AdminId,
                Action = AdminActionType.ComplexHidden,
                ComplexId = complex.Id,
                Reason = command.Reason,
                HiddenUntil = until,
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
            app.MapPost("admin/complexes/{id:guid}/hide", async (
                    Guid id,
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(user.UserId, id, ReasonRules.Clean(request.Reason), request.Days);
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(() => Results.NoContent(), CustomResults.Problem);
                })
                .ForAdmins()
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
