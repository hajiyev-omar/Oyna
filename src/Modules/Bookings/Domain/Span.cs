using NpgsqlTypes;

namespace Bookings.Domain;

/// <summary>A period <c>[)</c>.</summary>
internal readonly record struct Span(DateTimeOffset From, DateTimeOffset To)
{
    public const int StepMinutes = 30;

    public static Span Of(NpgsqlRange<DateTime> period) => new(new DateTimeOffset(period.LowerBound), new DateTimeOffset(period.UpperBound));

    public NpgsqlRange<DateTime> ToRange() => new(From.UtcDateTime, true, To.UtcDateTime, false);

    public bool Overlaps(Span other) => From < other.To && other.From < To;

    /// <summary>Null when they have nothing in common.</summary>
    public Span? Common(Span other) =>
        Overlaps(other) ? new Span(From > other.From ? From : other.From, To < other.To ? To : other.To) : null;

    /// <summary>What is left between the others, by time.</summary>
    public IEnumerable<Span> Without(IEnumerable<Span> others)
    {
        var from = From;
        foreach (var other in others.OrderBy(o => o.From))
        {
            if (from < other.From && from < To)
            {
                yield return new Span(from, other.From < To ? other.From : To);
            }

            from = other.To > from ? other.To : from;
        }

        if (from < To)
        {
            yield return new Span(from, To);
        }
    }

    /// <summary>The half hours it is made of.</summary>
    public IEnumerable<DateTimeOffset> Steps()
    {
        for (var at = From; at < To; at = at.AddMinutes(StepMinutes))
        {
            yield return at;
        }
    }

    public static bool IsOnStep(DateTimeOffset at) => at.UtcTicks % TimeSpan.FromMinutes(StepMinutes).Ticks == 0;

    /// <summary>The half hour that is running: a customer at the desk plays from it.</summary>
    public static DateTimeOffset CurrentStep(DateTimeOffset now) =>
        now.AddTicks(-(now.UtcTicks % TimeSpan.FromMinutes(StepMinutes).Ticks));
}
