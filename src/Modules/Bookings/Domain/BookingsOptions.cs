using Microsoft.Extensions.Options;

namespace Bookings.Domain;

/// <summary>
/// Platform settings (core document, "Настройки платформы"). Until the admin store exists they come from the
/// <c>Bookings</c> configuration section. Every value is copied into the booking at hold time.
/// </summary>
internal sealed class BookingsOptions
{
    public const string SectionName = "Bookings";

    public int HoldMinutes { get; init; } = 10;

    public int MinLeadMinutes { get; init; } = 60;

    public int CollectionLeadHours { get; init; } = 3;

    public int LateCollectionMinutes { get; init; } = 30;

    public int FreeCancellationHours { get; init; } = 24;

    public int MaxCollectingPerCaptain { get; init; } = 2;

    public int CommissionBps { get; init; } = 1000;
}

internal sealed class BookingsOptionsValidator : IValidateOptions<BookingsOptions>
{
    public ValidateOptionsResult Validate(string? name, BookingsOptions options)
    {
        var errors = new List<string>();

        if (options.HoldMinutes <= 0)
        {
            errors.Add("Bookings:HoldMinutes must be positive.");
        }

        if (options.LateCollectionMinutes <= 0)
        {
            errors.Add("Bookings:LateCollectionMinutes must be positive.");
        }

        // collection_deadline = max(start - lead, now + late) must stay before start (ck_deadline_before_start);
        // that holds for every accepted start only when the minimum lead is strictly longer than the late window.
        if (options.MinLeadMinutes <= options.LateCollectionMinutes)
        {
            errors.Add("Bookings:MinLeadMinutes must be greater than Bookings:LateCollectionMinutes.");
        }

        if (options.CollectionLeadHours < 0 || options.FreeCancellationHours < 0)
        {
            errors.Add("Bookings:CollectionLeadHours and FreeCancellationHours cannot be negative.");
        }

        if (options.MaxCollectingPerCaptain < 1)
        {
            errors.Add("Bookings:MaxCollectingPerCaptain must be at least 1.");
        }

        if (options.CommissionBps is < 0 or > 10_000)
        {
            errors.Add("Bookings:CommissionBps must be between 0 and 10000.");
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
