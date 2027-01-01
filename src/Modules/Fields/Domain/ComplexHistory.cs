namespace Fields.Domain;

/// <summary>
/// The hours, the prices and the switches of a complex on every day. A change counts from the day it was made. Before the first line of a
/// log the oldest known value holds: what that line says was there before, or what is there now when nothing has changed.
/// </summary>
/// <param name="complex">With hours, fields and prices.</param>
/// <param name="actions">Hours and switches, at least since the first day that is asked for.</param>
/// <param name="priceChanges">Of all fields, as <paramref name="actions"/>.</param>
internal sealed class ComplexHistory(
    Complex complex, IReadOnlyCollection<OwnerAction> actions, IReadOnlyCollection<PriceChange> priceChanges)
{
    public static readonly OwnerActionType[] Actions =
        [OwnerActionType.HoursChanged, OwnerActionType.FieldSwitchedOff, OwnerActionType.FieldSwitchedOn];

    private readonly TimeZoneInfo _zone = TimeZoneInfo.FindSystemTimeZoneById(complex.TimeZone);

    private readonly Timeline<IReadOnlyCollection<OpeningHours>> _hours = new(
        complex.Hours,
        actions.Where(a => a.Action == OwnerActionType.HoursChanged).Select(a => (
            a.Number, a.At,
            (IReadOnlyCollection<OpeningHours>)HistoryLog.ToHours(complex.Id, a.Before!),
            (IReadOnlyCollection<OpeningHours>)HistoryLog.ToHours(complex.Id, a.After!))),
        complex.TimeZone);

    private readonly Dictionary<Guid, Timeline<bool>> _active = complex.Fields.ToDictionary(f => f.Id, f => new Timeline<bool>(
        f.IsActive,
        actions.Where(a => a.FieldId == f.Id && a.Action != OwnerActionType.HoursChanged)
            .Select(a => (a.Number, a.At, a.Action == OwnerActionType.FieldSwitchedOff, a.Action == OwnerActionType.FieldSwitchedOn)),
        complex.TimeZone));

    private readonly Dictionary<Guid, Timeline<Lazy<IReadOnlyCollection<HourPrice>>>> _prices = [];

    /// <summary>The logs know everything from this day on.</summary>
    public DateOnly ExactSince => DateOf(complex.HistoryFrom);

    public WorkingDays Days => new(_zone, HoursOn);

    public IReadOnlyCollection<OpeningHours> HoursOn(DateOnly date) => _hours.On(date);

    public IReadOnlyCollection<HourPrice> PricesOn(Field field, DateOnly date) => PricesOf(field).On(date).Value;

    /// <summary>A field was not for sale before it was there.</summary>
    public bool IsForSaleOn(Field field, DateOnly date) => date >= DateOf(field.CreatedAt) && _active[field.Id].On(date);

    private Timeline<Lazy<IReadOnlyCollection<HourPrice>>> PricesOf(Field field)
    {
        if (!_prices.TryGetValue(field.Id, out var timeline))
        {
            _prices[field.Id] = timeline = new Timeline<Lazy<IReadOnlyCollection<HourPrice>>>(
                new Lazy<IReadOnlyCollection<HourPrice>>(() => field.Prices),
                priceChanges.Where(c => c.FieldId == field.Id).Select(c => (c.Number, c.At, Read(c, c.Before), Read(c, c.After))),
                complex.TimeZone);
        }

        return timeline;

        Lazy<IReadOnlyCollection<HourPrice>> Read(PriceChange change, string json) =>
            new(() => HistoryLog.ToPrices(field.Id, json, HoursOn(DateOf(change.At))));
    }

    private DateOnly DateOf(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, _zone).DateTime);

    private sealed class Timeline<T>(T current, IEnumerable<(long Number, DateTimeOffset At, T Before, T After)> changes, string timeZone)
    {
        private readonly List<(DateOnly Day, T Before, T After)> _changes =
        [
            .. changes.OrderBy(c => c.Number).Select(c => (
                DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(c.At, TimeZoneInfo.FindSystemTimeZoneById(timeZone)).DateTime), c.Before, c.After)),
        ];

        public T On(DateOnly date)
        {
            var last = _changes.FindLastIndex(c => c.Day <= date);
            return last >= 0 ? _changes[last].After
                : _changes.Count > 0 ? _changes[0].Before
                : current;
        }
    }
}
