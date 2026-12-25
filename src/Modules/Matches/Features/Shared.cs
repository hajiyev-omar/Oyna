using System.ComponentModel;
using Common.Validation;
using FluentValidation;
using Matches.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Players.Contracts;

namespace Matches.Features;

internal static class MatchRoutes
{
    public const string Matches = "matches";
    public const string One = "matches/{id:guid}";

    public static RouteHandlerBuilder ForMatches(this RouteHandlerBuilder route) =>
        route.WithTags("Matches").RequireAuthorization().Produces(StatusCodes.Status401Unauthorized);
}

/// <summary>"Kim qoşula bilər" of M-15 and M-18c, as it came.</summary>
internal interface IConditionsForm
{
    string Access { get; }

    int? RatingMin { get; }

    int? RatingMax { get; }

    string? NeededPosition { get; }

    /// <summary>Only after validation.</summary>
    Conditions ToConditions() => new(
        Enum.Parse<MatchAccess>(Access), RatingMin, RatingMax, ExactEnum.Parse<Position>(NeededPosition));
}

internal sealed class ConditionsRules : AbstractValidator<IConditionsForm>
{
    public ConditionsRules()
    {
        RuleFor(f => f.Access).Must(a => ExactEnum.Parse<MatchAccess>(a) is not null)
            .WithMessage($"The access is one of: {string.Join(", ", Enum.GetNames<MatchAccess>())}.");
        RuleFor(f => f.RatingMin).InclusiveBetween(0, Conditions.MaxRating);
        RuleFor(f => f.RatingMin).Null().When(f => f.Access == nameof(MatchAccess.Closed))
            .WithMessage("A closed match has no rating range.");
        RuleFor(f => f.RatingMax).InclusiveBetween(0, Conditions.MaxRating);
        RuleFor(f => f.RatingMax).Must((f, max) => max is null == f.RatingMin is null && !(max < f.RatingMin))
            .WithMessage("Both ends of the range or none, the higher one here.");
        RuleFor(f => f.NeededPosition).Must(p => p is null || ExactEnum.Parse<Position>(p) is not null)
            .WithMessage($"The position is one of: {string.Join(", ", Enum.GetNames<Position>())}, or null for any.");
        RuleFor(f => f.NeededPosition).Null().When(f => f.Access == nameof(MatchAccess.Closed))
            .WithMessage("A closed match needs no position.");
    }
}

internal static class PlayerReads
{
    public static async Task<PlayerSummary?> FindAsync(
        this IPlayersQueries players, Guid userId, CancellationToken cancellationToken) =>
        (await players.GetSummariesAsync([userId], cancellationToken)).GetValueOrDefault(userId);
}

internal sealed record FieldView(
    Guid Id,
    string Name,
    string ComplexName,
    string Address,
    string District,
    double Latitude,
    double Longitude,
    [property: Description("5x5, 6x6, 7x7, 8x8 or 11x11")] string Format,
    bool Indoor)
{
    public static FieldView Of(Match match) => new(
        match.FieldId, match.FieldName, match.ComplexName, match.Address, match.District,
        match.Location.Y, match.Location.X, match.Format, match.Indoor);
}
