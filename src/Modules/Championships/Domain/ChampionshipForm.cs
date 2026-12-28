using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Championships.Domain;

/// <summary>How the teams meet: qrup + pley-off, pley-off, liqa.</summary>
internal enum PlaySystem
{
    GroupsPlayOff,
    PlayOff,
    League,
}

/// <summary>What the admin fills in on A-12. Anything may be empty in a draft; what is there has passed <c>FormRequest.ToForm</c>.</summary>
internal sealed record ChampionshipForm(
    string? NameAz,
    string? NameRu,
    string? NameEn,
    string? Format,
    PlaySystem? PlaySystem,
    int? Places,
    DateOnly? StartsOn,
    DateOnly? EndsOn,
    DateOnly? RegistrationUntil,
    int? SquadSize,
    IReadOnlyList<Guid> ComplexIds,
    bool CorporateOnly,
    int? MinTeamRating,
    long? EntryFeeMinor,
    long? FirstPrizeMinor,
    long? SecondPrizeMinor,
    long? ThirdPrizeMinor)
{
    public const int MaxSquad = 16;   // the biggest roster of a team

    public static readonly IReadOnlyList<string> Formats = ["5x5", "6x6", "7x7"];

    private static readonly string[] Optional = [Names.MinTeamRating, Names.EntryFeeMinor, Names.PrizesMinor];

    /// <summary>The fields of docs/api/championships.yaml <c>Form</c>.</summary>
    internal static class Names
    {
        public const string Az = "name.az";
        public const string Ru = "name.ru";
        public const string En = "name.en";
        public const string Format = "format";
        public const string System = "system";
        public const string Places = "places";
        public const string StartsOn = "startsOn";
        public const string EndsOn = "endsOn";
        public const string RegistrationUntil = "registrationUntil";
        public const string SquadSize = "squadSize";
        public const string ComplexIds = "complexIds";
        public const string CorporateOnly = "corporateOnly";
        public const string MinTeamRating = "minTeamRating";
        public const string EntryFeeMinor = "entryFeeMinor";
        public const string PrizesMinor = "prizesMinor";
    }

    /// <summary>Every field as text, null when it is empty: to compare two forms, to find the gaps and for the log.</summary>
    private (string Name, string? Value)[] Values() =>
    [
        (Names.Az, NameAz),
        (Names.Ru, NameRu),
        (Names.En, NameEn),
        (Names.Format, Format),
        (Names.System, PlaySystem?.ToString()),
        (Names.Places, Text(Places)),
        (Names.StartsOn, Text(StartsOn)),
        (Names.EndsOn, Text(EndsOn)),
        (Names.RegistrationUntil, Text(RegistrationUntil)),
        (Names.SquadSize, Text(SquadSize)),
        (Names.ComplexIds, ComplexIds.Count == 0 ? null : string.Join(' ', ComplexIds)),
        (Names.CorporateOnly, CorporateOnly ? "true" : "false"),
        (Names.MinTeamRating, Text(MinTeamRating)),
        (Names.EntryFeeMinor, Text(EntryFeeMinor)),
        (Names.PrizesMinor, FirstPrizeMinor is null && SecondPrizeMinor is null && ThirdPrizeMinor is null
            ? null
            : $"{Text(FirstPrizeMinor)}/{Text(SecondPrizeMinor)}/{Text(ThirdPrizeMinor)}"),
    ];

    /// <summary>To tell a repeated request from another one with the same id.</summary>
    public byte[] Hash() => SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', Values().Select(v => v.Value))));

    public IReadOnlyList<(string Name, string? From, string? To)> ChangesTo(ChampionshipForm other) =>
    [
        .. Values().Zip(other.Values(), (from, to) => (from.Name, from.Value, to.Value)).Where(c => c.Item2 != c.Item3),
    ];

    /// <summary>Empty fields that a published championship needs.</summary>
    public IReadOnlyList<string> Missing() =>
        [.. Values().Where(v => v.Value is null && !Optional.Contains(v.Name)).Select(v => v.Name)];

    /// <summary>Fields of a complete form that do not fit together. Whether a day is over is not checked here.</summary>
    public IReadOnlyList<string> Mismatches()
    {
        var side = int.Parse(Format![..1], CultureInfo.InvariantCulture);
        (string Name, bool Fits)[] rules =
        [
            (Names.Places, PlacesFit(PlaySystem!.Value, Places!.Value)),
            (Names.SquadSize, SquadSize >= side && SquadSize <= MaxSquad),
            (Names.RegistrationUntil, RegistrationUntil < StartsOn),
            (Names.EndsOn, EndsOn >= StartsOn),
        ];
        return [.. rules.Where(r => !r.Fits).Select(r => r.Name)];
    }

    /// <summary>Groups of 4 and the best two of each always make a whole play-off.</summary>
    private static bool PlacesFit(PlaySystem system, int places) => system switch
    {
        Domain.PlaySystem.GroupsPlayOff => places is 8 or 16 or 32,
        Domain.PlaySystem.PlayOff => places is 4 or 8 or 16 or 32,
        _ => places is >= 3 and <= 20,
    };

    private static string? Text(IFormattable? value) =>
        value?.ToString(value is DateOnly ? "yyyy-MM-dd" : null, CultureInfo.InvariantCulture);
}
