using Championships.Domain;
using Championships.Features;
using Shouldly;

namespace Championships.UnitTests;

public sealed class ChampionshipFormTests
{
    private static readonly DateOnly Start = new(2027, 3, 20);

    private static readonly ChampionshipForm Complete = new(
        "Qış Kuboku", "Зимний кубок", "Winter Cup", "5x5", PlaySystem.GroupsPlayOff, 16, Start, Start.AddDays(7), Start.AddDays(-7), 8,
        [Guid.Parse("5a3d2c1e-0000-4000-8000-000000000001")], CorporateOnly: false, null, null, null, null, null);

    [Theory]
    [InlineData("GroupsPlayOff", "8 16 32")]
    [InlineData("PlayOff", "4 8 16 32")]
    [InlineData("League", "3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 19 20")]
    public void Every_system_should_have_its_numbers_of_teams(string system, string places) =>
        string.Join(' ', Enumerable.Range(1, 40).Where(p =>
                (Complete with { PlaySystem = Enum.Parse<PlaySystem>(system), Places = p }).Mismatches().Count == 0))
            .ShouldBe(places);

    [Theory]
    [InlineData("5x5", 5)]
    [InlineData("6x6", 6)]
    [InlineData("7x7", 7)]
    public void A_squad_should_be_one_side_at_least_and_a_whole_team_at_most(string format, int smallest) =>
        Enumerable.Range(1, 30).Where(s => (Complete with { Format = format, SquadSize = s }).Mismatches().Count == 0)
            .ShouldBe(Enumerable.Range(smallest, 16 - smallest + 1));

    [Fact]
    public void Days_should_be_in_order()
    {
        (Complete with { EndsOn = Start, RegistrationUntil = Start.AddDays(-1) }).Mismatches().ShouldBeEmpty();   // one day of play
        (Complete with { EndsOn = Start.AddDays(-1) }).Mismatches().ShouldBe(["endsOn"]);
        (Complete with { RegistrationUntil = Start }).Mismatches().ShouldBe(["registrationUntil"]);
    }

    [Fact]
    public void Every_value_should_change_the_hash_and_be_named()
    {
        ChampionshipForm[] all =
        [
            Complete with { NameAz = "Aaa" }, Complete with { NameRu = "Aaa" }, Complete with { NameEn = "Aaa" }, Complete with { Format = "6x6" },
            Complete with { PlaySystem = PlaySystem.League }, Complete with { Places = 8 }, Complete with { StartsOn = Start.AddDays(1) },
            Complete with { EndsOn = Start }, Complete with { RegistrationUntil = Start }, Complete with { SquadSize = 9 },
            Complete with { ComplexIds = [Guid.NewGuid()] }, Complete with { CorporateOnly = true }, Complete with { MinTeamRating = 1300 },
            Complete with { EntryFeeMinor = 0 }, Complete with { ThirdPrizeMinor = 0 },
        ];

        all.Select(f => Complete.ChangesTo(f).ShouldHaveSingleItem().Name).ShouldBe(
        [
            "name.az", "name.ru", "name.en", "format", "system", "places", "startsOn", "endsOn", "registrationUntil", "squadSize", "complexIds",
            "corporateOnly", "minTeamRating", "entryFeeMinor", "prizesMinor",
        ]);
        all.Append(Complete).Select(f => Convert.ToHexString(f.Hash())).Distinct().Count().ShouldBe(16);
        Complete.ChangesTo(Complete with { ComplexIds = [.. Complete.ComplexIds] }).ShouldBeEmpty();
    }

    [Fact]
    public void The_same_complex_twice_should_count_once()
    {
        var id = Guid.NewGuid();
        new ChampionshipFormRequest { ComplexIds = [id, id] }.ToForm().Value.ComplexIds.ShouldBe([id]);
        new ChampionshipFormRequest { ComplexIds = [.. Enumerable.Range(0, 21).Select(_ => Guid.NewGuid())] }
            .ToForm().Error.Code.ShouldBe("Validation.ComplexIds");
        new ChampionshipFormRequest { Name = new NameView(" ", null, "") }.ToForm().Value.Missing().ShouldContain("name.az");
    }
}
