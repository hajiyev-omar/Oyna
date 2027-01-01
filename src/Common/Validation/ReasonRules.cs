using FluentValidation;

namespace Common.Validation;

/// <summary>The reason an admin gives for an action: one rule for every module.</summary>
public static class ReasonRules
{
    private const int Min = 3;
    private const int Max = 500;

    public static IRuleBuilderOptions<T, string> ValidReason<T>(this IRuleBuilder<T, string> rule) =>
        rule.Must(r => r.Length is >= Min and <= Max && !r.Contains('\0')).WithMessage($"The text must be {Min} to {Max} characters.");

    /// <summary>No spaces around, never null.</summary>
    public static string Clean(string? reason) => reason?.Trim() ?? string.Empty;
}
