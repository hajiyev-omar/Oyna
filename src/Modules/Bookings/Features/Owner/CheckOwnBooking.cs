using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Bookings.Features.Owner;

/// <summary>POST /owner/own-bookings/check: "Yoxlama" of O-04b names the dates that are not free before anything is saved.</summary>
internal static class CheckOwnBooking
{
    internal sealed record Request(Guid FieldId, DateTimeOffset StartsAt, int Minutes, int Weeks = 1);

    internal sealed record Query(Caller Caller, OwnSlots Slots) : IQuery<Response>;

    /// <param name="PriceMinor">By the prices of the field; null where an hour has none.</param>
    internal sealed record Response(long? PriceMinor, IReadOnlyList<OwnDate> Dates);

    internal sealed class Handler(OwnerGate gate, OwnDates dates, TimeProvider clock) : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var place = await gate.FieldAsync(query.Caller, query.Slots.FieldId, Right.Everyday, cancellationToken);
            if (place.IsFailure)
            {
                return place.Error;
            }

            var now = clock.GetUtcNow();
            if (query.Slots.Check(now) is { } invalid)
            {
                return invalid;
            }

            var found = await dates.ReadAsync(query.Slots, now, cancellationToken);
            return new Response(found.PriceMinor, found.Dates);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{OwnerRoutes.OwnBookings}/check", async (
                    Request request, IUserContext user, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var slots = new OwnSlots(request.FieldId, request.StartsAt, request.Minutes, request.Weeks);
                    var result = await handler.Handle(new Query(user.ToCaller(), slots), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForOwnerSide()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
