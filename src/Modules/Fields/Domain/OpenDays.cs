using Common.Validation;

namespace Fields.Domain;

/// <summary>A day of the form of O-08, in the clock of the complex.</summary>
internal sealed record OpenDay(string? Day, string? OpensAt, string? ClosesAt)
{
    /// <summary>Monday first.</summary>
    public static IReadOnlyList<OpenDay> Of(IEnumerable<OpeningHours> hours) =>
    [
        .. hours.OrderBy(h => PriceGrid.Order(h.Day))
            .Select(h => new OpenDay(h.Day.ToString(), LocalHours.Format(h.OpensAt), LocalHours.Format(h.ClosesAt))),
    ];

    /// <summary>Null when it is no week: no day, a day twice, a wrong time, or a night that runs into the next day.</summary>
    public static IReadOnlyList<OpeningHours>? Parse(Guid complexId, IReadOnlyCollection<OpenDay> days)
    {
        var hours = new List<OpeningHours>();
        foreach (var day in days)
        {
            if (ExactEnum.Parse<DayOfWeek>(day?.Day) is not { } name
                || LocalHours.ParseRange(day!.OpensAt, day.ClosesAt) is not var (opens, closes)
                || hours.Any(h => h.Day == name))
            {
                return null;
            }

            hours.Add(new OpeningHours { ComplexId = complexId, Day = name, OpensAt = opens, ClosesAt = closes });
        }

        var overlaps = hours.Any(h => hours.Any(
            next => (int)next.Day == ((int)h.Day + 1) % 7 && next.OpensAt < h.ClosesAt - LocalHours.Day));
        return hours.Count == 0 || overlaps ? null : hours;
    }

    public static bool AreSame(IEnumerable<OpeningHours> first, IEnumerable<OpeningHours> second) =>
        first.Select(h => (h.Day, h.OpensAt, h.ClosesAt)).ToHashSet().SetEquals(second.Select(h => (h.Day, h.OpensAt, h.ClosesAt)));
}
