using Microsoft.Extensions.Options;

namespace Bookings.Domain;

/// <summary>
/// Collection and commission values from the time of online payment; they go away together with Matches.
/// Platform settings come from <see cref="Settings.Contracts.ISettingsQueries"/>.
/// </summary>
internal sealed class BookingsOptions
{
    public const string SectionName = "Bookings";

    /// <summary>The lowest <c>MinLeadMinutes</c> an admin can save.</summary>
    public const int LowestMinLeadMinutes = 45;

    public int CollectionLeadHours { get; init; } = 3;

    public int LateCollectionMinutes { get; init; } = 30;

    public int CommissionBps { get; init; } = 1000;
}

internal sealed class BookingsOptionsValidator : IValidateOptions<BookingsOptions>
{
    public ValidateOptionsResult Validate(string? name, BookingsOptions options)
    {
        var errors = new List<string>();

        if (options.LateCollectionMinutes <= 0)
        {
            errors.Add("Bookings:LateCollectionMinutes must be positive.");
        }

        // collection_deadline = max(start - lead, now + late) must stay before start (ck_deadline_before_start);
        // that holds for every accepted start only when the minimum lead is strictly longer than the late window.
        if (options.LateCollectionMinutes >= BookingsOptions.LowestMinLeadMinutes)
        {
            errors.Add($"Bookings:LateCollectionMinutes must be less than {BookingsOptions.LowestMinLeadMinutes}.");
        }

        if (options.CollectionLeadHours < 0)
        {
            errors.Add("Bookings:CollectionLeadHours cannot be negative.");
        }

        if (options.CommissionBps is < 0 or > 10_000)
        {
            errors.Add("Bookings:CommissionBps must be between 0 and 10000.");
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
