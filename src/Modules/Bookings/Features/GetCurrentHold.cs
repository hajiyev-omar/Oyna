using Bookings.Data;
using Bookings.Domain;
using Common.Endpoints;
using Common.Identity;
using Common.Messaging;
using Matches.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Bookings.Features;

/// <summary>GET /bookings/holds/current: go on with M-15 after a restart of the app.</summary>
internal static class GetCurrentHold
{
    public const string Route = "bookings/holds/current";

    internal sealed record Query(Guid UserId) : IQuery<HoldSlot.Response>;

    internal sealed class Handler(BookingsDbContext db, IMatchesQueries matches, TimeProvider clock)
        : IQueryHandler<Query, HoldSlot.Response>
    {
        public async Task<Result<HoldSlot.Response>> Handle(Query query, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            var hold = await db.Bookings.AsNoTracking().SingleOrDefaultAsync(
                b => b.HeldBy == query.UserId && b.Status == BookingStatus.Held && b.HoldExpiresAt > now, cancellationToken);
            return hold is null || (await matches.FindBookingsWithMatchAsync([hold.Id], cancellationToken)).Count > 0
                ? BookingErrors.HoldNotFound
                : HoldSlot.Response.Of(hold, now);
        }
    }

    internal sealed class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet(Route, async (
                    IUserContext user, IQueryHandler<Query, HoldSlot.Response> handler, CancellationToken cancellationToken) =>
                {
                    var result = await handler.Handle(new Query(user.UserId), cancellationToken);
                    return result.Match(Results.Ok, CustomResults.Problem);
                })
                .WithTags("Bookings")
                .RequireAuthorization(Policies.Player)
                .Produces<HoldSlot.Response>()
                .Produces(StatusCodes.Status401Unauthorized)
                .Produces(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
