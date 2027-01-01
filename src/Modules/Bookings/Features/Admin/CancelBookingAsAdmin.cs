using Bookings.Data;
using Bookings.Domain;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Common.Validation;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Bookings.Features.Admin;

/// <summary>POST /admin/bookings/{id}/cancel: one booking of any complex, except the hour of a championship game. No screen shows it.</summary>
internal static class CancelBookingAsAdmin
{
    internal sealed record Request(string? Reason);

    internal sealed record Command(Guid AdminId, Guid Id, string Reason) : ICommand;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator() => RuleFor(c => c.Reason).ValidReason();
    }

    internal sealed class Handler(BookingCancellation cancellation) : ICommandHandler<Command>
    {
        public Task<Result> Handle(Command command, CancellationToken cancellationToken) =>
            cancellation.RunAsync(
                command.Id, kind: null, new Actor(command.AdminId, ActorRole.Admin), command.Reason, cancellationToken);
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost("admin/bookings/{id:guid}/cancel", async (
                    Guid id, Request request, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                {
                    var command = new Command(user.UserId, id, ReasonRules.Clean(request.Reason));
                    var result = await handler.Handle(command, cancellationToken);
                    return result.Match(Results.NoContent, CustomResults.Problem);
                })
                .WithTags("Admin: bookings")
                .RequireAuthorization(Policies.Admin)
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .Produces(StatusCodes.Status401Unauthorized)
                .Produces(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
