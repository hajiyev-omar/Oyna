using System.Linq.Expressions;
using NetTopologySuite.Geometries;

namespace Fields.Domain;

/// <summary>A place with one or more fields. It exists only after an approval (or the Development seed).</summary>
internal sealed class Complex
{
    public const string Baku = "Asia/Baku";

    private Complex()
    {
    }

    public Guid Id { get; private set; }

    public Guid OwnerId { get; private set; }

    public Guid? ApplicationId { get; private set; }

    public string CompanyName { get; private set; } = null!;

    public string Voen { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    public string Address { get; private set; } = null!;

    public string District { get; private set; } = null!;

    /// <summary>X is the longitude, Y the latitude.</summary>
    public Point Location { get; private set; } = null!;

    public List<string> Amenities { get; private set; } = [];

    public string TimeZone { get; private set; } = null!;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? HiddenAt { get; private set; }

    /// <summary>Null while hidden: until an admin shows it.</summary>
    public DateTimeOffset? HiddenUntil { get; private set; }

    public string? HideReason { get; private set; }

    public List<Field> Fields { get; private set; } = [];

    public List<OpeningHours> Hours { get; private set; } = [];

    public List<ComplexPhoto> Photos { get; private set; } = [];

    /// <summary>A timed hiding ends by its date; nothing is updated in the row.</summary>
    public static Expression<Func<Complex, bool>> VisibleAt(DateTimeOffset now) =>
        c => c.HiddenAt == null || c.HiddenUntil <= now;

    public static Expression<Func<Complex, bool>> HiddenAtTime(DateTimeOffset now) =>
        c => c.HiddenAt != null && (c.HiddenUntil == null || c.HiddenUntil > now);

    public bool IsHiddenAt(DateTimeOffset now) => HiddenAt is not null && (HiddenUntil is null || HiddenUntil > now);

    /// <summary>From a complete form: every day has the same hours, every hour of a field the same price.</summary>
    public static Complex Create(
        Guid id, Guid ownerId, Guid? applicationId, ApplicationForm form, DateTimeOffset now, Guid[]? fieldIds = null)
    {
        var (opens, closes) = LocalHours.ParseRange(form.OpensAt, form.ClosesAt)
                              ?? throw new InvalidOperationException("The form has no opening hours.");
        var days = Enum.GetValues<DayOfWeek>();

        return new Complex
        {
            Id = id,
            OwnerId = ownerId,
            ApplicationId = applicationId,
            CompanyName = form.CompanyName!,
            Voen = form.Voen!,
            Name = form.ComplexName!,
            Address = form.Address!,
            District = form.District!,
            Location = new Point(form.Longitude!.Value, form.Latitude!.Value) { SRID = 4326 },
            Amenities = [.. form.Amenities ?? []],
            TimeZone = Baku,
            CreatedAt = now,
            Hours = [.. days.Select(day => new OpeningHours { ComplexId = id, Day = day, OpensAt = opens, ClosesAt = closes })],
            Fields = [.. form.Fields!.Select((f, i) => NewField(
                fieldIds?[i] ?? Guid.NewGuid(), id, f, i, days, opens, closes))],
        };
    }

    public void AddPhoto(ApplicationFile file) => Photos.Add(new ComplexPhoto
    {
        Id = Guid.NewGuid(),
        ComplexId = Id,
        Position = Photos.Count,
        StorageKey = file.StorageKey,
        ContentType = file.ContentType,
    });

    public void Hide(string reason, DateTimeOffset? until, DateTimeOffset now)
    {
        HiddenAt = now;
        HiddenUntil = until;
        HideReason = reason;
    }

    public void Show()
    {
        HiddenAt = null;
        HiddenUntil = null;
        HideReason = null;
    }

    private static Field NewField(
        Guid id, Guid complexId, FieldForm form, int position, DayOfWeek[] days, int opens, int closes) =>
        new()
        {
            Id = id,
            ComplexId = complexId,
            Position = position,
            Name = form.Name!,
            Format = form.Format!,
            Surface = form.Surface!,
            Indoor = form.Indoor,
            LengthMeters = form.LengthMeters,
            WidthMeters = form.WidthMeters,
            Prices = [.. days.Select(day => new HourPrice
            {
                FieldId = id, Day = day, FromMinute = opens, ToMinute = closes, PricePerHourMinor = form.PricePerHourMinor,
            })],
        };
}

internal sealed class Field
{
    public Guid Id { get; init; }

    public Guid ComplexId { get; init; }

    public int Position { get; init; }

    public string Name { get; init; } = null!;

    public string Format { get; init; } = null!;

    public string Surface { get; init; } = null!;

    public bool Indoor { get; init; }

    public int? LengthMeters { get; init; }

    public int? WidthMeters { get; init; }

    /// <summary>Grows with every saved change of the prices: a form that was opened before cannot overwrite it.</summary>
    public int PricesVersion { get; init; }

    public List<HourPrice> Prices { get; init; } = [];
}

/// <summary>Working hours of one day, in <see cref="LocalHours"/> minutes. No row: closed.</summary>
internal sealed class OpeningHours
{
    public Guid ComplexId { get; init; }

    public DayOfWeek Day { get; init; }

    public int OpensAt { get; init; }

    public int ClosesAt { get; init; }
}

/// <summary>One cell of the price grid. Hours after midnight belong to the day that opened.</summary>
internal sealed class HourPrice
{
    public Guid FieldId { get; init; }

    public DayOfWeek Day { get; init; }

    public int FromMinute { get; init; }

    public int ToMinute { get; init; }

    public long PricePerHourMinor { get; init; }
}

/// <summary>Public while the complex is visible. The id is not the id of the application's file.</summary>
internal sealed class ComplexPhoto
{
    public Guid Id { get; init; }

    public Guid ComplexId { get; init; }

    public int Position { get; init; }

    public string StorageKey { get; init; } = null!;

    public string ContentType { get; init; } = null!;
}
