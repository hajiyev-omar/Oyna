namespace Fields.Domain;

/// <summary>A cell of the form of O-10. Null is not for sale.</summary>
internal sealed record PriceCell(DayOfWeek Day, int FromMinute, int ToMinute, long? PricePerHourMinor)
{
    public static PriceCell Of(HourPrice price) => new(price.Day, price.FromMinute, price.ToMinute, price.PricePerHourMinor);
}

/// <summary>The prices of one field by day and hour. Hours after midnight belong to the day that opened.</summary>
internal static class PriceGrid
{
    public const long MinPrice = 100;
    public const long MaxPrice = 100_000;
    public const int MaxCells = 336;

    /// <summary>Monday first.</summary>
    public static readonly IReadOnlyList<DayOfWeek> Days =
    [
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday,
    ];

    /// <summary>Where the screen cuts the day.</summary>
    private static readonly int[] UsualCuts = [12 * 60, 17 * 60, 20 * 60];

    /// <summary>
    /// The prices of the opening hours. When the hours get shorter, the prices of the closed ones stay stored and work again when the hours
    /// come back; until then nobody sees them.
    /// </summary>
    public static IReadOnlyList<HourPrice> InHours(IReadOnlyCollection<OpeningHours> hours, IEnumerable<HourPrice> prices) =>
    [
        .. from price in prices
           let open = hours.FirstOrDefault(h => h.Day == price.Day)
           where open is not null
           from piece in Piece(price, Math.Max(price.FromMinute, open.OpensAt), Math.Min(price.ToMinute, open.ClosesAt))
           select piece,
    ];

    /// <summary>The other prices: of hours that are closed now.</summary>
    public static IReadOnlyList<HourPrice> OutsideHours(IReadOnlyCollection<OpeningHours> hours, IEnumerable<HourPrice> prices) =>
    [
        .. from price in prices
           let open = hours.FirstOrDefault(h => h.Day == price.Day)
           let opens = open?.OpensAt ?? price.ToMinute
           from piece in Piece(price, price.FromMinute, Math.Min(price.ToMinute, opens))
               .Concat(Piece(price, Math.Max(price.FromMinute, open?.ClosesAt ?? price.ToMinute), price.ToMinute))
           select piece,
    ];

    /// <summary>Whether an opening hour is not for sale.</summary>
    public static bool HasHoles(IReadOnlyCollection<OpeningHours> hours, IEnumerable<HourPrice> prices) =>
        InHours(hours, prices).Sum(p => p.ToMinute - p.FromMinute) < hours.Sum(h => h.ClosesAt - h.OpensAt);

    /// <summary>All days with the same columns, cut wherever a price changes on any of them.</summary>
    /// <param name="prices">Only of the opening hours.</param>
    public static IReadOnlyList<(PriceCell Cell, bool IsOpen)> Table(
        IReadOnlyCollection<OpeningHours> hours, IReadOnlyCollection<HourPrice> prices)
    {
        if (hours.Count == 0)
        {
            return [];
        }

        var (opens, closes) = (hours.Min(h => h.OpensAt), hours.Max(h => h.ClosesAt));
        int[] cuts =
        [
            .. UsualCuts
                .Concat(hours.SelectMany(h => new[] { h.OpensAt, h.ClosesAt }))
                .Concat(prices.SelectMany(p => new[] { p.FromMinute, p.ToMinute }))
                .Where(c => c >= opens && c <= closes)
                .Distinct().Order(),
        ];
        return
        [
            .. from day in Days
               from column in cuts.Zip(cuts.Skip(1))
               let isOpen = hours.Any(h => h.Day == day && h.OpensAt <= column.First && column.Second <= h.ClosesAt)
               let price = prices.FirstOrDefault(p => p.Day == day && p.FromMinute <= column.First && column.First < p.ToMinute)
               select (new PriceCell(day, column.First, column.Second, isOpen ? price?.PricePerHourMinor : null), isOpen),
        ];
    }

    /// <summary>"01:00" of Friday in a complex that opens at 10:00 is the night after Friday. Null when it is no time.</summary>
    public static (int From, int To)? ParseTime(IReadOnlyCollection<OpeningHours> hours, DayOfWeek day, string? from, string? to)
    {
        if (LocalHours.ParseRange(from, to) is not var (start, end))
        {
            return null;
        }

        var isNight = hours.FirstOrDefault(h => h.Day == day) is { } open && start < open.OpensAt;
        return isNight ? (start + LocalHours.Day, end + LocalHours.Day) : (start, end);
    }

    /// <summary>In the open hours, one price for an hour, whole AZN.</summary>
    public static bool IsValid(IReadOnlyCollection<OpeningHours> hours, IReadOnlyCollection<PriceCell> cells) =>
        cells.All(c =>
            c.PricePerHourMinor is null or (>= MinPrice and <= MaxPrice)
            && c.PricePerHourMinor.GetValueOrDefault() % 100 == 0
            && hours.Any(h => h.Day == c.Day && h.OpensAt <= c.FromMinute && c.ToMinute <= h.ClosesAt))
        && cells.GroupBy(c => c.Day).All(day =>
        {
            var sorted = day.OrderBy(c => c.FromMinute).ToList();
            return sorted.Zip(sorted.Skip(1)).All(pair => pair.First.ToMinute <= pair.Second.FromMinute);
        });

    /// <summary>What is stored: only hours with a price, equal neighbours joined.</summary>
    public static IReadOnlyList<HourPrice> ToPrices(Guid fieldId, IEnumerable<PriceCell> cells)
    {
        var prices = new List<HourPrice>();
        foreach (var cell in cells.Where(c => c.PricePerHourMinor is not null).OrderBy(c => Order(c.Day)).ThenBy(c => c.FromMinute))
        {
            var from = cell.FromMinute;
            if (prices.LastOrDefault() is { } last
                && (last.Day, last.ToMinute, last.PricePerHourMinor) == (cell.Day, cell.FromMinute, cell.PricePerHourMinor!.Value))
            {
                from = last.FromMinute;
                prices.RemoveAt(prices.Count - 1);
            }

            prices.Add(new HourPrice
            {
                FieldId = fieldId, Day = cell.Day, FromMinute = from, ToMinute = cell.ToMinute, PricePerHourMinor = cell.PricePerHourMinor!.Value,
            });
        }

        return prices;
    }

    /// <summary>The same prices at the same hours, however they are cut.</summary>
    public static bool AreSame(IReadOnlyCollection<HourPrice> first, IReadOnlyCollection<HourPrice> second) =>
        Cut(first).SequenceEqual(Cut(second));

    /// <summary>Saturday and Sunday, in whole AZN; half an AZN goes up.</summary>
    public static IReadOnlyList<PriceCell> WeekendPlus10(IReadOnlyCollection<PriceCell> cells) =>
    [
        .. cells.Select(c => c.Day is DayOfWeek.Saturday or DayOfWeek.Sunday && c.PricePerHourMinor is { } price
            ? c with { PricePerHourMinor = Math.Min(MaxPrice, 100 * (long)Math.Round(price * 11 / 1000m, MidpointRounding.AwayFromZero)) }
            : c),
    ];

    private static IEnumerable<(DayOfWeek, int, int, long)> Cut(IReadOnlyCollection<HourPrice> prices) =>
        ToPrices(Guid.Empty, prices.Select(PriceCell.Of))
            .Select(p => (p.Day, p.FromMinute, p.ToMinute, p.PricePerHourMinor));

    /// <summary>Monday first.</summary>
    public static int Order(DayOfWeek day) => ((int)day + 6) % 7;

    private static IEnumerable<HourPrice> Piece(HourPrice price, int from, int to) => from >= to ? [] :
    [
        new HourPrice
        {
            FieldId = price.FieldId, Day = price.Day, FromMinute = from, ToMinute = to, PricePerHourMinor = price.PricePerHourMinor,
        },
    ];
}
