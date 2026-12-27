using Common.Files;
using Shouldly;
using Teams.Data;
using Teams.Domain;
using Teams.Features;

namespace Teams.UnitTests;

public sealed class TeamsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly TeamDetails Details = new("Yasamal FC", "Yasamal", "5x5", JoinPolicy.ByRequest);

    private static CreateTeam.Command Valid =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Yasamal FC", "Yasamal", "5x5", "ByRequest");

    private static string? ErrorOf(CreateTeam.Command command) =>
        new CreateTeam.Validator().Validate(command).Errors.FirstOrDefault()?.PropertyName;

    // ---- form ----

    [Theory]
    [InlineData("Nəsimi 7", true)]
    [InlineData("7 Boys", true)]
    [InlineData("A&B United-2 O'Neil F.C.", true)]
    [InlineData("Ə", false)]
    [InlineData(" Ə ", false)]
    [InlineData(null, false)]
    [InlineData("-FC", false)]
    [InlineData("FC\u0000", false)]
    [InlineData("<b>FC</b>", false)]
    public void A_name_should_be_letters_and_digits(string? name, bool valid) => TeamName.IsValid(name).ShouldBe(valid);

    [Fact]
    public void Each_wrong_value_should_be_named()
    {
        ErrorOf(Valid).ShouldBeNull();
        ErrorOf(Valid with { Name = new string('a', 41) }).ShouldBe("Name");
        ErrorOf(Valid with { District = "Gəncə" }).ShouldBe("District");
        ErrorOf(Valid with { District = null! }).ShouldBe("District");
        ErrorOf(Valid with { Format = "8x8" }).ShouldBe("Format");
        ErrorOf(Valid with { Format = null! }).ShouldBe("Format");
        ErrorOf(Valid with { JoinPolicy = "2" }).ShouldBe("JoinPolicy");
        ErrorOf(Valid with { JoinPolicy = null! }).ShouldBe("JoinPolicy");
        ErrorOf(Valid with { RequestId = Guid.Empty }).ShouldBe("RequestId");
    }

    [Fact]
    public void The_hash_should_change_with_every_value()
    {
        TeamDetails[] all =
        [
            Details, Details with { Name = "Yasamal" }, Details with { District = "Nəsimi" }, Details with { Format = "6x6" },
            Details with { JoinPolicy = JoinPolicy.Everyone },
        ];

        all.Select(d => Convert.ToHexString(d.Hash())).Distinct().Count().ShouldBe(all.Length);
        (Details with { }).Hash().ShouldBe(Details.Hash());
    }

    // ---- roster ----

    [Fact]
    public void A_new_member_should_get_the_lowest_free_place_up_to_sixteen()
    {
        var (team, captain, _) = Team.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Details, 1200, Now);
        var members = new List<Member> { captain };
        for (var i = 2; i <= Roster.MaxMembers; i++)
        {
            var added = new Roster(team, members).Add(Guid.NewGuid(), Now).Value;
            added.Place.ShouldBe((short)i);
            members.Add(added);
        }

        new Roster(team, members).Add(Guid.NewGuid(), Now).Error.ShouldBe(TeamsErrors.TeamFull);

        members.RemoveAll(m => m.Place is 5 or 9);
        new Roster(team, members).Add(Guid.NewGuid(), Now).Value.Place.ShouldBe((short)5);
    }

    [Theory]
    [InlineData("Captain", "Deputy", null)]
    [InlineData("Captain", "Player", null)]
    [InlineData("Captain", "Captain", "Teams.IsCaptain")]
    [InlineData("Deputy", "Player", null)]
    [InlineData("Deputy", "Deputy", "Teams.NotAllowed")]
    [InlineData("Deputy", "Captain", "Teams.NotAllowed")]
    [InlineData("Player", "Player", "Teams.NotAllowed")]
    [InlineData("Player", "Captain", "Teams.NotAllowed")]
    public void Removing_should_depend_on_both_roles(string actor, string target, string? error)
    {
        var (team, captain, _) = Team.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Details, 1200, Now);
        Member Of(TeamRole role, int place) => role == TeamRole.Captain ? captain : new Member(team.Id, Guid.NewGuid(), place, role, Now);
        var (from, to) = (Of(Enum.Parse<TeamRole>(actor), 2), Of(Enum.Parse<TeamRole>(target), 3));

        var result = new Roster(team, new[] { captain, from, to }.Distinct().ToList()).Remove(from.PlayerId, to.PlayerId);

        (result.IsSuccess ? null : result.Error.Code).ShouldBe(error);
    }

    // ---- rating ----

    [Fact]
    public void The_rating_should_be_hidden_until_the_fifth_match()
    {
        var options = new TeamsOptions();
        var (team, _, start) = Team.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Details, options.StartRating, Now);
        (start.Kind, start.RatingAfter).ShouldBe((RatingChangeKind.Start, 1200));

        for (var match = 1; match <= 5; match++)
        {
            team.VisibleRating(options.NewMatches).ShouldBeNull();
            team.ApplyMatch(Guid.NewGuid(), MatchResult.Win, delta: 10, kFactor: 48, Now).RatingAfter.ShouldBe(1200 + (match * 10));
        }

        team.VisibleRating(options.NewMatches).ShouldBe(1250);
    }

    [Fact]
    public void The_seeded_teams_should_be_possible()
    {
        DevelopmentSeed.Specs.Length.ShouldBe(14);
        foreach (var spec in DevelopmentSeed.Specs)
        {
            var deltas = DevelopmentSeed.Deltas(spec, startRating: 1200);
            (1200 + deltas.Sum()).ShouldBe(spec.Rating, spec.Name);
            deltas.Select((d, i) => Math.Abs(d) <= DevelopmentSeed.KOf(i)).ShouldAllBe(ok => ok, spec.Name);
            deltas.Where((_, i) => spec.Results[i] == 'W').ShouldAllBe(d => d > 0, spec.Name);
            spec.Players.Distinct().Count().ShouldBe(spec.Players.Length, spec.Name);
            spec.Players.Length.ShouldBeInRange(1, Roster.MaxMembers);
            spec.Players.ShouldAllBe(p => p >= 0 && p < 84);
        }

        // The teams of the championships share nobody with anyone.
        var more = DevelopmentSeed.Specs.Skip(6).SelectMany(s => s.Players).ToList();
        (more.Count, more.Distinct().Count(), more.Min()).ShouldBe((64, 64, 20));

        // M-31: 24 matches, 15 wins, 3 draws, 6 losses.
        var yasamal = DevelopmentSeed.Specs[0].Results;
        (yasamal.Count(r => r == 'W'), yasamal.Count(r => r == 'D'), yasamal.Count(r => r == 'L')).ShouldBe((15, 3, 6));
    }

    // ---- logo ----

    [Fact]
    public void The_size_should_be_read_from_the_header()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, .. "IHDR"u8, 0, 0, 1, 0, 0, 0, 2, 1];
        ImageSize.Read(png).ShouldBe((256, 513));
        ImageSize.Read(png.AsSpan(0, 23)).ShouldBeNull();

        // An APP0 segment, a table (C4) that is not a frame, a fill byte, then a progressive frame: height first.
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 9, 9, 0xFF, 0xC4, 0, 3, 9, 0xFF, 0xFF, 0xC2, 0, 11, 8, 2, 1, 1, 0, 3];
        ImageSize.Read(jpeg).ShouldBe((256, 513));
        for (var length = 0; length < 23; length++)
        {
            ImageSize.Read(jpeg.AsSpan(0, length)).ShouldBeNull($"cut after {length} bytes");
        }

        ImageSize.Read([0xFF, 0xD8, 0xFF, 0xDA, 0, 4, 9, 9, 0xFF, 0xC0, 0, 11, 8, 1, 0, 1, 0]).ShouldBeNull();
        ImageSize.Read([0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0]).ShouldBeNull();
        ImageSize.Read("%PDF-1.7"u8).ShouldBeNull();
    }
}
