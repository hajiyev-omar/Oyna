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

    /// <summary>Guards the form of O-08: grows with every save of it and with every decision of an admin.</summary>
    public int SettingsVersion { get; private set; }

    /// <summary>From here on every change of hours, prices and switches is in the logs. Later than the creation for the first complexes.</summary>
    public DateTimeOffset HistoryFrom { get; private set; }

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
            HistoryFrom = now,
            Hours = [.. days.Select(day => new OpeningHours { ComplexId = id, Day = day, OpensAt = opens, ClosesAt = closes })],
            Fields =
            [
                .. form.Fields!.Select((f, i) =>
                {
                    var field = Field.Create(fieldIds?[i] ?? Guid.NewGuid(), id, i, FieldLook.Of(f), now);
                    field.Prices.AddRange(days.Select(day => new HourPrice
                    {
                        FieldId = field.Id, Day = day, FromMinute = opens, ToMinute = closes, PricePerHourMinor = f.PricePerHourMinor,
                    }));
                    return field;
                }),
            ],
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

    public void ChangeAmenities(IReadOnlyCollection<string> amenities) => Amenities = [.. amenities];

    /// <summary>Every save of the form that changed something, and every decision about its change.</summary>
    public void SettingsSaved() => SettingsVersion++;

    public ComplexLook Look() => new(
        Name, Address, District, Location.Y, Location.X, [.. Photos.OrderBy(p => p.Position).Select(p => p.Id)]);

    /// <summary>An approved change. The caller has added the new photos and removes those that are not in it.</summary>
    public void Show(ComplexLook look)
    {
        Name = look.Name;
        Address = look.Address;
        District = look.District;
        Location = new Point(look.Longitude, look.Latitude) { SRID = 4326 };
        SettingsSaved();
    }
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

    public int Position { get; set; }

    public string StorageKey { get; init; } = null!;

    public string ContentType { get; init; } = null!;
}
