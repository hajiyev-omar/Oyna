using Common.Identity;
using Common.Validation;
using Community.Domain;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Players.Contracts;
using SharedKernel;

namespace Community.Features;

/// <summary>Null in an answer means that the account is gone, or that the message is official.</summary>
internal sealed record AuthorView(Guid Id, string Name, int? Rating, bool IsNew)
{
    public static AuthorView? Of(Guid? id, IReadOnlyDictionary<Guid, PlayerSummary> players) =>
        id is { } known && players.TryGetValue(known, out var player)
            ? new AuthorView(known, player.Name, player.Rating, player.IsNew)
            : null;
}

internal sealed record ComplexView(Guid Id, string Name)
{
    public static ComplexView? Of(Topic topic) => topic.ComplexId is { } id ? new ComplexView(id, topic.ComplexName!) : null;
}

internal static class ForumChecks
{
    public static IRuleBuilderOptions<T, string> ValidText<T>(this IRuleBuilder<T, string> rule) =>
        rule.Must(t => ForumRules.IsText(t, 1, ForumRules.MaxText)).WithMessage($"The text must be 1 to {ForumRules.MaxText} characters.");

    public static async Task<bool> HasProfileAsync(this IPlayersQueries players, Guid userId, CancellationToken cancellationToken) =>
        (await players.GetSummariesAsync([userId], cancellationToken)).ContainsKey(userId);

    public static Error? PageSize(int pageSize) =>
        pageSize is < 1 or > MaxPageSize ? Error.Validation("Validation.PageSize", $"The page size is 1 to {MaxPageSize}.") : null;

    public const int DefaultPageSize = 20;
    private const int MaxPageSize = 50;
}

internal static class ForumRoutes
{
    public const string Forum = "forum";
    public const string Topics = "forum/topics";
    public const string Topic = "forum/topics/{id:guid}";
    public const string Message = "forum/messages/{id:guid}";
    public const string AdminComplaints = "admin/forum/complaints";
    public const string AdminMessage = "admin/forum/messages/{id:guid}";
    public const string AdminTopic = "admin/forum/topics/{id:guid}";
    public const string AdminPlayer = "admin/forum/players/{id:guid}";

    public static RouteHandlerBuilder ForPlayers(this RouteHandlerBuilder route) =>
        route.WithTags("Forum").RequireAuthorization().Produces(StatusCodes.Status401Unauthorized);

    public static RouteHandlerBuilder ForAdmins(this RouteHandlerBuilder route) =>
        route.WithTags("Admin: forum")
            .RequireAuthorization(Policies.Admin)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

    /// <summary>For the actions that change one thing and answer with nothing.</summary>
    public static RouteHandlerBuilder ForAdminActions(this RouteHandlerBuilder route) =>
        route.ForAdmins()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}
