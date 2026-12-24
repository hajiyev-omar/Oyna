namespace Fields.Domain;

/// <summary>
/// What the applicant fills in, saved as it is (jsonb). Everything may be empty until the application is submitted;
/// what is present has passed <c>SaveApplication.Validator</c>.
/// </summary>
internal sealed record ApplicationForm(
    string? CompanyName = null,
    string? Voen = null,
    string? DirectorName = null,
    string? ComplexName = null,
    string? Address = null,
    string? District = null,
    double? Latitude = null,
    double? Longitude = null,
    IReadOnlyList<string>? Amenities = null,
    string? OpensAt = null,
    string? ClosesAt = null,
    IReadOnlyList<FieldForm>? Fields = null)
{
    public ApplicationForm Cleaned() => this with
    {
        CompanyName = Clean(CompanyName),
        Voen = Clean(Voen),
        DirectorName = Clean(DirectorName),
        ComplexName = Clean(ComplexName),
        Address = Clean(Address),
        District = Clean(District),
        OpensAt = Clean(OpensAt),
        ClosesAt = Clean(ClosesAt),
        Fields = Fields?.Select(f => f is null ? new FieldForm() : f with { Name = Clean(f.Name) }).ToList(),
    };

    /// <summary>Names of the empty parts, as in docs/api/fields.yaml.</summary>
    public IEnumerable<string> Missing()
    {
        (string Name, bool Empty)[] parts =
        [
            ("companyName", CompanyName is null),
            ("voen", Voen is null),
            ("directorName", DirectorName is null),
            ("complexName", ComplexName is null),
            ("address", Address is null),
            ("district", District is null),
            ("latitude", Latitude is null),
            ("longitude", Longitude is null),
            ("opensAt", OpensAt is null),
            ("closesAt", ClosesAt is null),
            ("fields", Fields is not { Count: > 0 }),
        ];
        return parts.Where(p => p.Empty).Select(p => p.Name);
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

internal sealed record FieldForm(
    string? Name = null,
    string? Format = null,
    string? Surface = null,
    bool Indoor = false,
    int? LengthMeters = null,
    int? WidthMeters = null,
    long PricePerHourMinor = 0);

/// <summary>Closed lists of docs/api/fields.yaml.</summary>
internal static class FieldValues
{
    public static readonly string[] Formats = ["5x5", "6x6", "7x7", "8x8", "11x11"];
    public static readonly string[] Surfaces = ["ArtificialGrass", "NaturalGrass", "Parquet", "Rubber"];
    public static readonly string[] Amenities = ["Shower", "Parking", "Lighting", "ChangingRoom", "Cafe", "Stands"];
}
