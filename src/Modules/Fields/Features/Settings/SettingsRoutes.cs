using Common.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Fields.Features.Settings;

internal static class SettingsRoutes
{
    public const string Settings = "owner/complexes/{complexId:guid}/settings";
    public const string Photos = "owner/complexes/{complexId:guid}/photos";
    public const string NewField = "owner/complexes/{complexId:guid}/fields";
    public const string OneField = "owner/fields/{fieldId:guid}";

    public static RouteHandlerBuilder ForOwnerSettings(this RouteHandlerBuilder route) =>
        route
            .WithTags("Owner: settings")
            .RequireAuthorization(Policies.Owner)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
}
