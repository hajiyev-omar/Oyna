using System.Text.Json;
using Common.Validation;

namespace Fields.Domain;

/// <summary>The JSON of hours and prices in the logs. Minutes are for the program, the texts are for people.</summary>
internal static class HistoryLog
{
    public static string Of(IEnumerable<OpeningHours> hours) => JsonSerializer.Serialize(
        hours.OrderBy(h => PriceGrid.Order(h.Day)).Select(h => new HoursLine(h.Day.ToString(), h.OpensAt, h.ClosesAt)), JsonSerializerOptions.Web);

    public static string Of(IEnumerable<HourPrice> prices) => JsonSerializer.Serialize(
        prices.OrderBy(p => PriceGrid.Order(p.Day)).ThenBy(p => p.FromMinute).Select(p => new PriceLine(
            p.Day.ToString(), LocalHours.FormatStart(p.FromMinute), LocalHours.Format(p.ToMinute), p.PricePerHourMinor, p.FromMinute, p.ToMinute)),
        JsonSerializerOptions.Web);

    public static IReadOnlyList<OpeningHours> ToHours(Guid complexId, string json) =>
    [
        .. JsonSerializer.Deserialize<List<HoursLine>>(json, JsonSerializerOptions.Web)!.Select(h => new OpeningHours
        {
            ComplexId = complexId, Day = ExactEnum.Parse<DayOfWeek>(h.Day)!.Value, OpensAt = h.OpensAt, ClosesAt = h.ClosesAt,
        }),
    ];

    /// <param name="hours">Of that time: the first lines had no minutes, and "01:00" is after midnight only for who opens later.</param>
    public static IReadOnlyList<HourPrice> ToPrices(Guid fieldId, string json, IReadOnlyCollection<OpeningHours> hours) =>
    [
        .. JsonSerializer.Deserialize<List<PriceLine>>(json, JsonSerializerOptions.Web)!.Select(line =>
        {
            var day = ExactEnum.Parse<DayOfWeek>(line.Day)!.Value;
            var (from, to) = line is { FromMinute: { } first, ToMinute: { } last }
                ? (first, last)
                : PriceGrid.ParseTime(hours, day, line.From, line.To)!.Value;
            return new HourPrice { FieldId = fieldId, Day = day, FromMinute = from, ToMinute = to, PricePerHourMinor = line.PricePerHourMinor };
        }),
    ];

    private sealed record HoursLine(string Day, int OpensAt, int ClosesAt);

    private sealed record PriceLine(string Day, string From, string To, long PricePerHourMinor, int? FromMinute = null, int? ToMinute = null);
}
