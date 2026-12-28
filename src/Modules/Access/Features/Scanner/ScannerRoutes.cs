using Common.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Access.Features.Scanner;

internal static class ScannerRoutes
{
    public const string Complexes = "scanner/complexes";
    public const string Scans = "scanner/scans";
    public const string CheckIns = "scanner/check-ins";
    public const string ManualEntries = "scanner/manual-entries";
    public const string OfflineEntries = "scanner/offline-entries";

    /// <summary>The role opens the route; which complex the caller works at is asked by every handler, see <see cref="StaffGate"/>.</summary>
    public static RouteHandlerBuilder ForScanner(this RouteHandlerBuilder route) =>
        route
            .WithTags("Scanner")
            .RequireAuthorization(Policies.Staff)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
}
