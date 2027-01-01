using Common.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Bookings.Features.Owner;

internal static class OwnerRoutes
{
    public const string Workplaces = "owner/workplaces";
    public const string OneComplex = "owner/complexes/{complexId:guid}";
    public const string Bookings = "owner/bookings";
    public const string OwnBookings = "owner/own-bookings";
    public const string Closings = "owner/closings";

    /// <summary>The policy lets in owners and staff; <see cref="OwnerGate"/> decides about the complex.</summary>
    public static RouteHandlerBuilder ForOwnerSide(this RouteHandlerBuilder route) =>
        route
            .WithTags("Owner panel")
            .RequireAuthorization(Policies.OwnerSide)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

    public static Caller ToCaller(this IUserContext user) => new(user.UserId, user.IsInRole(Roles.Owner));
}
