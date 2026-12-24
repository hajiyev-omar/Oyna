using Microsoft.Extensions.Options;

namespace Teams.Domain;

internal sealed class TeamsOptions
{
    public const string SectionName = "Teams";

    /// <summary>The same for every team. An average of the players would tell the hidden ratings of new ones.</summary>
    public int StartRating { get; init; } = 1200;

    /// <summary>Until this many rated matches a team is "Yeni": no rating and no place in the list.</summary>
    public int NewMatches { get; init; } = 5;
}

internal sealed class TeamsOptionsValidator : IValidateOptions<TeamsOptions>
{
    public ValidateOptionsResult Validate(string? name, TeamsOptions options) =>
        options is { StartRating: > 0, NewMatches: >= 0 }
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail("Teams:StartRating must be positive and Teams:NewMatches not negative.");
}
