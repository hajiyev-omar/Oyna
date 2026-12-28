using Common.Identity;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Matches.Features.Disputes;

internal static class DisputeRoutes
{
    public const string One = "disputes/{id:guid}";
    public const string Admin = "admin/disputes";
    public const string AdminOne = "admin/disputes/{id:guid}";

    public static RouteHandlerBuilder ForParties(this RouteHandlerBuilder route) =>
        route.WithTags("Match disputes")
            .RequireAuthorization()
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

    public static RouteHandlerBuilder ForAdmins(this RouteHandlerBuilder route) =>
        route.WithTags("Admin: disputes")
            .RequireAuthorization(Policies.Admin)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
}

internal static class StatementRules
{
    private const int Min = 3;
    private const int Max = 1000;

    public static IRuleBuilderOptions<T, string> ValidStatement<T>(this IRuleBuilder<T, string> rule) =>
        rule.Must(t => t.Length is >= Min and <= Max && !t.Contains('\0')).WithMessage($"The text must be {Min} to {Max} characters.");
}
