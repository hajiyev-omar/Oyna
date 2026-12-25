namespace Common.Text;

/// <summary>The districts of Baku, spelled as in the complexes of Fields.</summary>
public static class Districts
{
    public static readonly IReadOnlyList<string> All =
    [
        "Binəqədi", "Nərimanov", "Nəsimi", "Nizami", "Pirallahı", "Qaradağ",
        "Sabunçu", "Səbail", "Suraxanı", "Xətai", "Xəzər", "Yasamal",
    ];
}

public static class BakuTime
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Baku");

    public static DateTimeOffset Local(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, Zone);

    public static DateTimeOffset MonthStart(DateTimeOffset now)
    {
        var local = Local(now);
        return DayStart(new DateOnly(local.Year, local.Month, 1));
    }

    public static DateTimeOffset DayStart(DateOnly date)
    {
        var start = date.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(start, Zone.GetUtcOffset(start)).ToUniversalTime();
    }
}
