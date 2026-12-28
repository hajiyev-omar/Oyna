using System.ComponentModel;
using Championships.Domain;
using Common.Text;
using Common.Validation;
using SharedKernel;

namespace Championships.Features;

/// <summary>The form of A-12 as the client sends it. Everything may be empty.</summary>
internal record ChampionshipFormRequest
{
    private const int MinName = 3;
    private const int MaxName = 80;
    private const int MaxComplexes = 20;
    private const int MaxRating = 5000;
    private const long MaxMoneyMinor = 10_000_000;   // 100 000 AZN

    public NameView? Name { get; init; }

    [Description("5x5, 6x6 or 7x7")]
    public string? Format { get; init; }

    [Description("GroupsPlayOff, PlayOff or League")]
    public string? System { get; init; }

    public int? Places { get; init; }

    public DateOnly? StartsOn { get; init; }

    public DateOnly? EndsOn { get; init; }

    [Description("The last day of the registration")]
    public DateOnly? RegistrationUntil { get; init; }

    public int? SquadSize { get; init; }

    public IReadOnlyList<Guid>? ComplexIds { get; init; }

    public bool CorporateOnly { get; init; }

    public int? MinTeamRating { get; init; }

    public long? EntryFeeMinor { get; init; }

    public PrizesView? PrizesMinor { get; init; }

    /// <summary>Checks each value alone. Whether they fit together is a question of publishing.</summary>
    public Result<ChampionshipForm> ToForm()
    {
        var form = new ChampionshipForm(
            Clean(Name?.Az), Clean(Name?.Ru), Clean(Name?.En), Format, ExactEnum.Parse<PlaySystem>(System), Places, StartsOn, EndsOn,
            RegistrationUntil, SquadSize, [.. (ComplexIds ?? []).Distinct()], CorporateOnly, MinTeamRating, EntryFeeMinor,
            PrizesMinor?.First, PrizesMinor?.Second, PrizesMinor?.Third);

        (string Name, bool IsValid, string Rule)[] rules =
        [
            ("Name", new[] { form.NameAz, form.NameRu, form.NameEn }.All(n => n is null or { Length: >= MinName and <= MaxName }),
                $"A name is {MinName} to {MaxName} characters."),
            ("Format", Format is null || ChampionshipForm.Formats.Contains(Format),
                $"The format is one of: {string.Join(", ", ChampionshipForm.Formats)}."),
            ("System", System is null || form.PlaySystem is not null,
                $"The system is one of: {string.Join(", ", Enum.GetNames<PlaySystem>())}."),
            ("Places", Places is null or (>= 3 and <= 32), "The number of teams is 3 to 32."),
            ("StartsOn", IsDay(StartsOn), "The day is out of range."),
            ("EndsOn", IsDay(EndsOn), "The day is out of range."),
            ("RegistrationUntil", IsDay(RegistrationUntil), "The day is out of range."),
            ("SquadSize", SquadSize is null or (>= 5 and <= ChampionshipForm.MaxSquad),
                $"The squad is 5 to {ChampionshipForm.MaxSquad} players."),
            ("ComplexIds", form.ComplexIds.Count <= MaxComplexes, $"At most {MaxComplexes} complexes."),
            ("MinTeamRating", MinTeamRating is null or (>= 1 and <= MaxRating), $"The rating is 1 to {MaxRating}."),
            ("EntryFeeMinor", IsMoney(EntryFeeMinor), $"The amount is 0 to {MaxMoneyMinor}."),
            ("PrizesMinor", IsMoney(form.FirstPrizeMinor) && IsMoney(form.SecondPrizeMinor) && IsMoney(form.ThirdPrizeMinor),
                $"The amount is 0 to {MaxMoneyMinor}."),
        ];
        return rules.FirstOrDefault(r => !r.IsValid) is { Name: { } name } wrong
            ? Error.Validation($"Validation.{name}", wrong.Rule)
            : form;
    }

    private static string? Clean(string? name) => string.IsNullOrWhiteSpace(name) ? null : NameText.Clean(name);

    private static bool IsDay(DateOnly? day) => day is null or { Year: >= 2020 and <= 2100 };

    private static bool IsMoney(long? minor) => minor is null or (>= 0 and <= MaxMoneyMinor);
}

/// <summary>The same form in an answer.</summary>
internal sealed record FormView(
    NameView Name,
    string? Format,
    string? System,
    int? Places,
    DateOnly? StartsOn,
    DateOnly? EndsOn,
    DateOnly? RegistrationUntil,
    int? SquadSize,
    IReadOnlyList<Guid> ComplexIds,
    bool CorporateOnly,
    int? MinTeamRating,
    long? EntryFeeMinor,
    PrizesView PrizesMinor)
{
    public static FormView Of(ChampionshipForm form) => new(
        new NameView(form.NameAz, form.NameRu, form.NameEn), form.Format, form.PlaySystem?.ToString(), form.Places, form.StartsOn,
        form.EndsOn, form.RegistrationUntil, form.SquadSize, form.ComplexIds, form.CorporateOnly, form.MinTeamRating,
        form.EntryFeeMinor, new PrizesView(form.FirstPrizeMinor, form.SecondPrizeMinor, form.ThirdPrizeMinor));
}
