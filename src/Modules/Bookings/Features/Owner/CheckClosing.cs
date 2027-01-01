using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SharedKernel;

namespace Bookings.Features.Owner;

/// <summary>POST /owner/closings/check: the bookings in the period, before the owner decides about them.</summary>
internal static class CheckClosing
{
    internal sealed record Query(Caller Caller, ClosingPeriod Period) : IQuery<Response>;

    internal sealed record Response(IReadOnlyList<Affected> Affected);

    internal sealed class Handler(OwnerGate gate, OccupiedTime occupied, ClosingPreview preview, TimeProvider clock)
        : IQueryHandler<Query, Response>
    {
        public async Task<Result<Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var place = await gate.FieldAsync(query.Caller, query.Period.FieldId, Right.OwnerOnly, cancellationToken);
            if (place.IsFailure)
            {
                return place.Error;
            }

            var now = clock.GetUtcNow();
            if (query.Period.Check(now) is { } invalid)
            {
                return invalid;
            }

            var live = await occupied.ReadAsync([query.Period.FieldId], query.Period.Time, now, cancellationToken);
            return new Response(await preview.DescribeAsync(live, now, cancellationToken));
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapPost($"{OwnerRoutes.Closings}/check", async (
                    ClosingPeriod request, IUserContext user, IQueryHandler<Query, Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.ToCaller(), request), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .ForOwnerSide()
                .Produces<Response>()
                .ProducesProblem(StatusCodes.Status400BadRequest);
    }
}
