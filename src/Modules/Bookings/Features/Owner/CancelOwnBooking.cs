using System.ComponentModel;
using Bookings.Data;
using Bookings.Domain;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Bookings.Features.Owner;

/// <summary>POST /owner/own-bookings/{id}/cancel: one date, or this one and all later ones of its repeat. Managers may do it too.</summary>
internal static class CancelOwnBooking
{
    private const string This = "This";
    private const string ThisAndLater = "ThisAndLater";

    internal sealed record Request([property: Description("This or ThisAndLater")] string? Scope);

    internal sealed record Command(Caller Caller, Guid Id, string? Scope) : ICommand;

    internal sealed class Validator : AbstractValidator<Command>
    {
        public Validator() =>
            RuleFor(c => c.Scope).Must(s => s is This or ThisAndLater).WithMessage("The scope is This or ThisAndLater.");
    }

    internal sealed class Handler(OwnerGate gate, BookingCancellation cancellation) : ICommandHandler<Command>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken)
        {
            var found = await gate.BookingAsync(command.Caller, command.Id, Right.Everyday, cancellationToken);
            return found.IsFailure
                ? found.Error
                : await cancellation.RunAsync(
                    command.Id, BookingKind.Own, found.Value.Place.Actor, reason: null, cancellationToken, command.Scope == ThisAndLater);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{OwnerRoutes.OwnBookings}/{{id:guid}}/cancel", async (
                    Guid id, Request request, IUserContext user, ICommandHandler<Command> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Command(user.ToCaller(), id, request.Scope), cancellationToken);
                    return result.Match(Results.NoContent, CustomResults.Problem);
                })
                .ForOwnerSide()
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
