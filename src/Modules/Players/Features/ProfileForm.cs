using FluentValidation;
using Players.Domain;

namespace Players.Features;

/// <summary>What creating and changing a profile have in common.</summary>
internal interface IProfileForm
{
    string Name { get; }

    string Position { get; }

    string District { get; }
}

internal sealed class ProfileFormRules : AbstractValidator<IProfileForm>
{
    public ProfileFormRules()
    {
        RuleFor(f => f.Name).Must(PlayerName.IsValid)
            .WithMessage($"The name is {PlayerName.MinLength} to {PlayerName.MaxLength} letters, spaces, - ' and .");
        RuleFor(f => f.Position).Must(p => ExactEnum.Parse<Position>(p) is not null)
            .WithMessage($"The position is one of: {string.Join(", ", Enum.GetNames<Position>())}.");
        RuleFor(f => f.District).Must(Districts.All.Contains).WithMessage(PlayersErrors.InvalidDistrict.Description);
    }
}

internal static class ExactEnum
{
    /// <summary>Exact names only: Enum.Parse would also take numbers.</summary>
    public static T? Parse<T>(string? name)
        where T : struct, Enum =>
        name is not null && Enum.GetNames<T>().Contains(name) ? Enum.Parse<T>(name) : null;
}
