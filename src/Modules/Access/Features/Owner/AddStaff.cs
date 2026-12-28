using System.Text.RegularExpressions;
using Access.Contracts;
using Access.Data;
using Access.Data.Configurations;
using Access.Domain;
using Common.Data;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Common.Text;
using Common.Validation;
using Fields.Contracts;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;
using Wolverine.EntityFrameworkCore;

namespace Access.Features.Owner;

/// <summary>POST /owner/staff (O-11). The role Staff follows the event; the person signs in with the usual SMS code.</summary>
internal static partial class AddStaff
{
    internal sealed record Request(Guid ComplexId, string? Phone, string? Name, string? Role);

    internal sealed record Command(Guid OwnerId, Guid ComplexId, string Phone, string Name, StaffRole? Role) : ICommand<Response>;

    internal sealed record Response(StaffMemberDto Member, bool IsNew);

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(c => c.Phone).Must(p => PhoneNumber().IsMatch(p)).WithMessage("The phone must be +994 followed by 9 digits.");
            RuleFor(c => c.Name).Length(2, 50);
            RuleFor(c => c.Role).NotNull().WithMessage("The role is one of: Scanner, Manager.");
        }
    }

    internal sealed class Handler(
        AccessDbContext db, IDbContextOutbox<AccessDbContext> outbox, IFieldsQueries fields, TimeProvider clock)
        : ICommandHandler<Command, Response>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken)
        {
            var names = (await fields.GetComplexesOfOwnerAsync(command.OwnerId, cancellationToken)).ToDictionary(c => c.Id, c => c.Name);
            if (!names.ContainsKey(command.ComplexId))
            {
                return AccessErrors.ComplexNotFound;
            }

            var now = clock.GetUtcNow();
            var added = await FindAsync(command, cancellationToken) is null ? await TryAddAsync(command, now, cancellationToken) : null;
            // Not added: the same person was there before, or came from a second request a moment ago.
            var member = added ?? await FindAsync(command, cancellationToken);
            if (member is null || member.Name != command.Name || member.Role != command.Role)
            {
                return AccessErrors.AlreadyStaff;
            }

            var dto = await StaffMemberDto.ListAsync(db, db.Staff.Where(s => s.Id == member.Id), names, now, cancellationToken);
            return new Response(dto.Single(), IsNew: added is not null);
        }

        private Task<StaffMember?> FindAsync(Command command, CancellationToken cancellationToken) =>
            db.Staff.AsNoTracking().SingleOrDefaultAsync(
                s => s.ComplexId == command.ComplexId && s.Phone == command.Phone && s.RemovedAt == null, cancellationToken);

        private async Task<StaffMember?> TryAddAsync(Command command, DateTimeOffset now, CancellationToken cancellationToken)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var member = StaffMember.Add(command.ComplexId, command.Phone, command.Name, command.Role!.Value, now);
            db.Staff.Add(member);
            db.StaffActions.Add(new StaffAction
            {
                Id = Guid.NewGuid(), StaffId = member.Id, OwnerId = command.OwnerId, Action = StaffActionType.Added, At = now,
            });
            await outbox.PublishAsync(new StaffChangedV1(
                Guid.NewGuid(), now, member.Version, member.Id, member.Phone, UserId: null, command.OwnerId));
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation(StaffMemberConfiguration.OnePerComplex))
            {
                await transaction.RollbackAsync(cancellationToken);
                db.ChangeTracker.Clear();
                return null;
            }

            await transaction.CommitAsync(cancellationToken);
            await outbox.FlushOutgoingMessagesAsync();
            return member;
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost(OwnerRoutes.Staff, async (
                    Request request,
                    IUserContext user,
                    ICommandHandler<Command, Response> handler,
                    CancellationToken cancellationToken) =>
                {
                    var command = new Command(
                        user.UserId, request.ComplexId, request.Phone?.Trim() ?? string.Empty, NameText.Clean(request.Name ?? string.Empty),
                        ExactEnum.Parse<StaffRole>(request.Role));
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(
                        r => r.IsNew ? Results.Created($"/api/v1/{OwnerRoutes.Staff}/{r.Member.Id}", r.Member) : Results.Ok(r.Member),
                        CustomResults.Problem);
                })
                .ForOwners()
                .Produces<StaffMemberDto>(StatusCodes.Status201Created)
                .Produces<StaffMemberDto>()
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }

    [GeneratedRegex(@"^\+994[0-9]{9}\z", RegexOptions.CultureInvariant)]
    private static partial Regex PhoneNumber();
}
