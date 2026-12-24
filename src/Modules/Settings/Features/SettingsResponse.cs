using Common.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Settings.Domain;

namespace Settings.Features;

/// <summary>The answer of GET and PUT /admin/settings.</summary>
internal sealed record SettingsResponse(
    int Version,
    DateTimeOffset ChangedAt,
    Guid? ChangedBy,
    int FreeCancellationHours,
    int ActiveMatchLimit,
    int HoldMinutes,
    int MinLeadMinutes,
    int EntryOpensMinutes,
    int SecondCaptainHours,
    int NoResultHours,
    int AutoBlockNoShows)
{
    public static SettingsResponse From(SettingsVersion settings) => new(
        settings.Version,
        settings.ChangedAt,
        settings.ChangedBy,
        settings.FreeCancellationHours,
        settings.ActiveMatchLimit,
        settings.HoldMinutes,
        settings.MinLeadMinutes,
        settings.EntryOpensMinutes,
        settings.SecondCaptainHours,
        settings.NoResultHours,
        settings.AutoBlockNoShows);
}

internal static class SettingsRoutes
{
    public const string Settings = "admin/settings";

    public static RouteHandlerBuilder ForAdmins(this RouteHandlerBuilder route) =>
        route.WithTags("Admin: settings")
            .RequireAuthorization(Policies.Admin)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
}
