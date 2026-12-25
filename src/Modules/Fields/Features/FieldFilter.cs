using System.ComponentModel;
using System.Globalization;
using Common.Text;
using Fields.Domain;
using Microsoft.AspNetCore.Mvc;
using SharedKernel;

namespace Fields.Features;

/// <summary>The query string of the list and the map, as it came.</summary>
internal sealed record FieldFilterRequest
{
    [FromQuery(Name = "search"), Description("Part of the name of the complex or of the district")]
    public string? Search { get; init; }

    [FromQuery(Name = "date"), Description("Working day, 2026-12-31")]
    public string? Date { get; init; }

    [FromQuery(Name = "from"), Description("18:00, together with to and date")]
    public string? From { get; init; }

    [FromQuery(Name = "to"), Description("23:00; up to 06:00 is the next day")]
    public string? To { get; init; }

    [FromQuery(Name = "format"), Description("5x5, 6x6, 7x7, 8x8 or 11x11")]
    public string? Format { get; init; }

    [FromQuery(Name = "indoor")]
    public bool? Indoor { get; init; }

    [FromQuery(Name = "priceFromMinor"), Description("Per hour, in qəpik")]
    public long? PriceFromMinor { get; init; }

    [FromQuery(Name = "priceToMinor")]
    public long? PriceToMinor { get; init; }

    [FromQuery(Name = "amenities"), Description("The complex has all of them")]
    public string[]? Amenities { get; init; }

    [FromQuery(Name = "complexId")]
    public Guid? ComplexId { get; init; }

    [FromQuery(Name = "latitude"), Description("Where the player is, together with longitude")]
    public double? Latitude { get; init; }

    [FromQuery(Name = "longitude")]
    public double? Longitude { get; init; }
}

/// <summary>A checked filter. <see cref="Window"/> is in <see cref="LocalHours"/> minutes.</summary>
internal sealed record FieldFilter(
    string? Search,
    DateOnly? Date,
    (int From, int To)? Window,
    string? Format,
    bool? Indoor,
    long PriceFrom,
    long PriceTo,
    IReadOnlyList<string> Amenities,
    Guid? ComplexId,
    (double Latitude, double Longitude)? Location)
{
    private const int MaxSearch = 100;

    public bool HasPrice => PriceFrom > 0 || PriceTo < long.MaxValue;

    public static Result<FieldFilter> Parse(FieldFilterRequest request, DateTimeOffset now)
    {
        if (request.Search?.Length > MaxSearch)
        {
            return Invalid("Search", $"At most {MaxSearch} characters.");
        }

        DateOnly? date = null;
        if (request.Date is not null)
        {
            var parsed = ParseDate(request.Date, now);
            if (parsed.IsFailure)
            {
                return parsed.Error;
            }

            date = parsed.Value;
        }

        (int From, int To)? window = null;
        if (request.From is not null || request.To is not null)
        {
            if (date is null)
            {
                return Invalid("Date", "A time needs a date.");
            }

            if (LocalHours.Parse(request.From) is null)
            {
                return Invalid("From", "A time like 18:00, on the half hour, together with to.");
            }

            window = LocalHours.ParseRange(request.From, request.To);
            if (window is null)
            {
                return Invalid("To", "A time like 23:00, on the half hour, after from; up to 06:00 is the next day.");
            }
        }

        if (request.Format is not null && !FieldValues.Formats.Contains(request.Format))
        {
            return Invalid("Format", "Not a format.");
        }

        if (request.PriceFromMinor < 0)
        {
            return Invalid("PriceFromMinor", "Not negative.");
        }

        if (request.PriceToMinor < (request.PriceFromMinor ?? 0))
        {
            return Invalid("PriceToMinor", "Not less than priceFromMinor.");
        }

        var amenities = request.Amenities ?? [];
        if (amenities.Any(a => !FieldValues.Amenities.Contains(a)))
        {
            return Invalid("Amenities", "Not an amenity.");
        }

        (double, double)? location = null;
        if (request.Latitude is not null || request.Longitude is not null)
        {
            // Written so that NaN fails too.
            if (!(request.Latitude is >= -90 and <= 90))
            {
                return Invalid("Latitude", "-90 to 90, together with longitude.");
            }

            if (!(request.Longitude is >= -180 and <= 180))
            {
                return Invalid("Longitude", "-180 to 180, together with latitude.");
            }

            location = (request.Latitude.Value, request.Longitude.Value);
        }

        return new FieldFilter(
            string.IsNullOrWhiteSpace(request.Search) ? null : NameText.Fold(request.Search),
            date,
            window,
            request.Format,
            request.Indoor,
            request.PriceFromMinor ?? 0,
            request.PriceToMinor ?? long.MaxValue,
            [.. amenities.Distinct()],
            request.ComplexId,
            location);
    }

    /// <summary>From yesterday, whose night may still be open. Every complex is in Baku for now.</summary>
    public static Result<DateOnly> ParseDate(string? text, DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(BakuTime.Local(now).DateTime);
        return DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
               && date >= today.AddDays(-1)
               && date <= today.AddDays(FreeHours.MaxDaysAhead)
            ? date
            : Invalid("Date", $"A date like 2026-12-31, from yesterday to {FreeHours.MaxDaysAhead} days ahead.");
    }

    public bool MatchesText(string complexName, string district) =>
        Search is null
        || NameText.Fold(complexName).Contains(Search, StringComparison.Ordinal)
        || NameText.Fold(district).Contains(Search, StringComparison.Ordinal);

    public bool MatchesPrice(long pricePerHour) => pricePerHour >= PriceFrom && pricePerHour <= PriceTo;

    /// <summary>A window after midnight, 00:00–03:00, also means the end of the working day: 24:00–27:00.</summary>
    public bool MatchesTime(HourStart start) =>
        Window is not { } window
        || Fits(start.Minute, window)
        || Fits(start.Minute - LocalHours.Day, window);

    private static bool Fits(int minute, (int From, int To) window) =>
        minute >= window.From && minute + SlotPricing.MinBookingMinutes <= window.To;

    private static Error Invalid(string property, string message) => Error.Validation($"Validation.{property}", message);
}
