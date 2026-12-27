using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Common.Identity;
using Common.Text;
using IntegrationTests.Bookings;
using IntegrationTests.Fields;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Shouldly;
using Teams.Contracts;

namespace IntegrationTests.Teams;

/// <summary>HTTP contract of docs/api/teams.yaml over the real Api, the real database and a real S3 storage.</summary>
[Collection(PostgresCollection.Name)]
public sealed class TeamsApiTests(PostgresFixture postgres, FilesFixture files) : IClassFixture<FilesFixture>, IAsyncLifetime
{
    private const string Url = "/api/v1/teams";
    private const string Rating = "/api/v1/teams/rating";

    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);
    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres, new Dictionary<string, string?>(files.Settings), clock: _clock);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    // ---- creating and changing ----

    [Fact]
    public async Task A_team_should_be_created_with_its_captain_and_a_repeat_should_not_make_another()
    {
        var captain = await NewPlayerAsync("Ömər");
        var requestId = Guid.NewGuid();
        var name = NewName("Şahin");

        var created = await CreateAsync(captain, $"  {name}  ", requestId: requestId);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var team = await JsonOf(created);
        var id = team.GetProperty("id").GetGuid();
        created.Headers.Location!.ToString().ShouldBe($"{Url}/{id}");
        team.GetProperty("name").GetString().ShouldBe(name);
        ShouldBeNew(team);
        team.GetProperty("place").ValueKind.ShouldBe(JsonValueKind.Null);
        team.GetProperty("logoUpdatedAt").ValueKind.ShouldBe(JsonValueKind.Null);
        (team.GetProperty("memberCount").GetInt32(), team.GetProperty("maxMembers").GetInt32()).ShouldBe((1, 16));
        var member = team.GetProperty("members").EnumerateArray().ShouldHaveSingleItem();
        (member.GetProperty("id").GetGuid(), member.GetProperty("name").GetString(), member.GetProperty("role").GetString())
            .ShouldBe((captain.Id, "Ömər", "Captain"));
        team.GetProperty("me").GetRawText().ShouldBe("""{"membership":"Member","role":"Captain","requestCount":0}""");

        var repeated = await CreateAsync(captain, name, requestId: requestId);
        repeated.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await JsonOf(repeated)).GetProperty("id").GetGuid().ShouldBe(id);
        (await CodeOf(await CreateAsync(captain, name, requestId: requestId, format: "7x7"), HttpStatusCode.Conflict))
            .ShouldBe("Teams.RequestIdReused");

        // The same id from another player is another request, and the name is taken in any spelling.
        var other = await NewPlayerAsync("Other");
        (await CodeOf(await CreateAsync(other, NameText.Fold(name).ToUpperInvariant(), requestId: requestId), HttpStatusCode.Conflict))
            .ShouldBe("Teams.NameTaken");
        (await CreateAsync(other, NewName(), requestId: requestId)).StatusCode.ShouldBe(HttpStatusCode.Created);

        (await CodeOf(await CreateAsync(NewUser(), NewName()), HttpStatusCode.NotFound)).ShouldBe("Teams.ProfileNotFound");
        (await CodeOf(await CreateAsync(captain, NewName(), format: "8x8"), HttpStatusCode.BadRequest)).ShouldBe("Validation.Format");
        (await CodeOf(await CreateAsync(captain, NewName(), requestId: Guid.Empty), HttpStatusCode.BadRequest)).ShouldBe("Validation.RequestId");
        (await _factory.ClientFor(null).GetAsync($"{Url}/{id}")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeOf(await captain.Http.GetAsync($"{Url}/{Guid.NewGuid()}"), HttpStatusCode.NotFound)).ShouldBe("Teams.TeamNotFound");
    }

    [Fact]
    public async Task Parallel_creations_should_make_one_team()
    {
        for (var round = 0; round < 5; round++)
        {
            var (a, b) = (await NewPlayerAsync("Aa"), await NewPlayerAsync("Bb"));
            var (name, requestId) = (NewName(), Guid.NewGuid());

            var repeats = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => CreateAsync(a, name, requestId: requestId)));
            repeats.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
            repeats.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(7);

            var wanted = NewName();
            var rivals = await Task.WhenAll(CreateAsync(a, wanted), CreateAsync(b, wanted.ToUpperInvariant()));
            rivals.Select(r => r.StatusCode).ShouldBe([HttpStatusCode.Created, HttpStatusCode.Conflict], ignoreOrder: true);
            (await CodeOf(rivals.Single(r => r.StatusCode == HttpStatusCode.Conflict), HttpStatusCode.Conflict)).ShouldBe("Teams.NameTaken");
        }
    }

    [Fact]
    public async Task Only_the_captain_should_change_the_team()
    {
        var team = await NewTeamAsync("Everyone");
        var deputy = await JoinedAsync(team, "Deputy");
        var taken = NewName();
        await CreateAsync(deputy, taken);
        var name = NewName();

        (await CodeOf(await PutAsync(deputy, team, name), HttpStatusCode.Forbidden)).ShouldBe("Teams.NotAllowed");
        (await CodeOf(await PutAsync(NewUser(), team, name), HttpStatusCode.Forbidden)).ShouldBe("Teams.NotAllowed");
        (await CodeOf(await PutAsync(team.Captain, team, taken), HttpStatusCode.Conflict)).ShouldBe("Teams.NameTaken");
        (await CodeOf(await PutAsync(team.Captain, team, "-"), HttpStatusCode.BadRequest)).ShouldBe("Validation.Name");
        var changed = await JsonOf(await PutAsync(team.Captain, team, name));
        (changed.GetProperty("name").GetString(), changed.GetProperty("format").GetString(), changed.GetProperty("joinPolicy").GetString())
            .ShouldBe((name, "7x7", "ByInvitation"));
        (await PutAsync(team.Captain, team, name.ToUpperInvariant())).StatusCode.ShouldBe(HttpStatusCode.OK, "its own name in capitals");
    }

    // ---- logo ----

    [Fact]
    public async Task The_logo_should_be_checked_shown_to_everyone_and_replaced()
    {
        var team = await NewTeamAsync();
        var deputy = await JoinedAsync(team, "Deputy");
        var guest = NewUser();
        (await CodeOf(await guest.Http.GetAsync($"{Url}/{team.Id}/logo"), HttpStatusCode.NotFound)).ShouldBe("Teams.LogoNotFound");

        (await CodeOf(await UploadAsync(team.Captain, team, "%PDF-1.7"u8.ToArray()), HttpStatusCode.BadRequest)).ShouldBe("Teams.LogoTypeNotAllowed");
        (await CodeOf(await UploadAsync(team.Captain, team, Png(300, 300)[..20]), HttpStatusCode.BadRequest)).ShouldBe("Teams.LogoTypeNotAllowed");
        (await CodeOf(await UploadAsync(team.Captain, team, Png(300, 301)), HttpStatusCode.BadRequest)).ShouldBe("Teams.LogoNotSquare");
        (await CodeOf(await UploadAsync(team.Captain, team, Png(255, 255)), HttpStatusCode.BadRequest)).ShouldBe("Teams.LogoTooSmall");
        (await CodeOf(await UploadAsync(team.Captain, team, new byte[(10 * 1024 * 1024) + 1]), HttpStatusCode.BadRequest)).ShouldBe("Teams.LogoTooLarge");
        (await CodeOf(await UploadAsync(deputy, team, Png(256, 256)), HttpStatusCode.Forbidden)).ShouldBe("Teams.NotAllowed");
        (await files.KeysAsync($"teams/{team.Id}/")).ShouldBeEmpty();

        await JsonOf(await UploadAsync(team.Captain, team, Png(256, 256)));
        var second = Png(512, 512);
        (await JsonOf(await UploadAsync(team.Captain, team, second))).GetProperty("logoUpdatedAt").ValueKind.ShouldBe(JsonValueKind.String);
        (await files.KeysAsync($"teams/{team.Id}/")).Length.ShouldBe(1);

        var logo = await guest.Http.GetAsync($"{Url}/{team.Id}/logo");
        (await logo.Content.ReadAsByteArrayAsync()).ShouldBe(second);
        logo.Content.Headers.ContentType!.MediaType.ShouldBe("image/png");
        logo.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        (await _factory.ClientFor(null).GetAsync($"{Url}/{team.Id}/logo")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_logo_whose_row_was_not_saved_should_leave_no_file()
    {
        var team = await NewTeamAsync();
        await ExecuteAsync("ALTER TABLE teams.teams ADD CONSTRAINT ck_test CHECK (logo_key IS NULL) NOT VALID");
        try
        {
            (await UploadAsync(team.Captain, team, Png(256, 256))).StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        }
        finally
        {
            await ExecuteAsync("ALTER TABLE teams.teams DROP CONSTRAINT ck_test");
        }

        (await files.KeysAsync($"teams/{team.Id}/")).ShouldBeEmpty();
    }

    // ---- joining ----

    [Fact]
    public async Task Joining_should_follow_the_policy()
    {
        var open = await NewTeamAsync("Everyone");
        var player = await NewPlayerAsync("Player");
        (await JoinAsync(player, open)).ShouldBe("Member");
        (await JoinAsync(player, open)).ShouldBe("Member");
        (await MeAsync(player, open)).GetRawText().ShouldBe("""{"membership":"Member","role":"Player","requestCount":null}""");

        var closed = await NewTeamAsync("ByInvitation");
        (await CodeOf(await PostAsync(player, closed, "join"), HttpStatusCode.Conflict)).ShouldBe("Teams.InvitationOnly");
        (await InviteAsync(closed.Captain, closed, player)).ShouldBe("Invited");
        (await InviteAsync(closed.Captain, closed, player)).ShouldBe("Invited");
        (await MembershipAsync(player, closed)).ShouldBe("Invited");
        (await JoinAsync(player, closed)).ShouldBe("Member");
        (await InviteAsync(closed.Captain, closed, player)).ShouldBe("Member");

        (await CodeOf(await PostAsync(NewUser(), open, "join"), HttpStatusCode.NotFound)).ShouldBe("Teams.ProfileNotFound");
        (await CodeOf(await player.Http.PostAsync($"{Url}/{Guid.NewGuid()}/join", null), HttpStatusCode.NotFound)).ShouldBe("Teams.TeamNotFound");
        (await CodeOf(await PostAsync(closed.Captain, closed, $"invitations/{Guid.NewGuid()}"), HttpStatusCode.NotFound)).ShouldBe("Teams.PlayerNotFound");
    }

    [Fact]
    public async Task A_request_should_be_answered_by_the_team_only()
    {
        var team = await NewTeamAsync("ByRequest");
        var (asker, member) = (await NewPlayerAsync("Asker"), await JoinedAsync(team, "Player"));

        (await JoinAsync(asker, team)).ShouldBe("RequestSent");
        (await JoinAsync(asker, team)).ShouldBe("RequestSent");
        (await MeAsync(team.Captain, team)).GetProperty("requestCount").GetInt32().ShouldBe(1);
        foreach (var stranger in new[] { asker, member })
        {
            (await CodeOf(await AnswerAsync(stranger, team, asker, "accept"), HttpStatusCode.Forbidden)).ShouldBe("Teams.NotAllowed");
            (await CodeOf(await AnswerAsync(stranger, team, asker, "decline"), HttpStatusCode.Forbidden)).ShouldBe("Teams.NotAllowed");
            (await CodeOf(await PostAsync(stranger, team, $"invitations/{asker.Id}"), HttpStatusCode.Forbidden)).ShouldBe("Teams.NotAllowed");
            (await CodeOf(await stranger.Http.GetAsync($"{Url}/{team.Id}/requests"), HttpStatusCode.Forbidden)).ShouldBe("Teams.NotAllowed");
        }

        // The player cannot turn their own request into an invitation.
        (await CodeOf(await PostAsync(asker, team, "invitation/accept"), HttpStatusCode.NotFound)).ShouldBe("Teams.InvitationNotFound");
        (await PostAsync(asker, team, "invitation/decline")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await MembershipAsync(asker, team)).ShouldBe("RequestSent");

        (await AnswerAsync(team.Captain, team, asker, "decline")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await AnswerAsync(team.Captain, team, asker, "decline")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await CodeOf(await AnswerAsync(team.Captain, team, asker, "accept"), HttpStatusCode.NotFound)).ShouldBe("Teams.RequestNotFound");
        (await MembershipAsync(asker, team)).ShouldBe("None");

        var deputy = await JoinedAsync(team, "Deputy");
        await JoinAsync(asker, team);
        (await AnswerAsync(deputy, team, asker, "accept")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await AnswerAsync(deputy, team, asker, "accept")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await CodeOf(await AnswerAsync(deputy, team, asker, "decline"), HttpStatusCode.Conflict)).ShouldBe("Teams.AlreadyMember");
        (await MembershipAsync(asker, team)).ShouldBe("Member");
        (await OpenJoinsAsync(team)).ShouldBe(0);
    }

    [Fact]
    public async Task An_invitation_should_be_answered_by_the_player_only()
    {
        var team = await NewTeamAsync("ByInvitation");
        var player = await NewPlayerAsync("Invited");
        await InviteAsync(team.Captain, team, player);

        (await CodeOf(await AnswerAsync(team.Captain, team, player, "accept"), HttpStatusCode.NotFound)).ShouldBe("Teams.RequestNotFound");
        (await AnswerAsync(team.Captain, team, player, "decline")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await MembershipAsync(player, team)).ShouldBe("Invited", "the team cannot answer for the player");
        (await JsonOf(await team.Captain.Http.GetAsync($"{Url}/{team.Id}/requests"))).GetProperty("total").GetInt32().ShouldBe(0);

        (await PostAsync(player, team, "invitation/decline")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await MembershipAsync(player, team)).ShouldBe("None");
        await InviteAsync(team.Captain, team, player);
        (await PostAsync(player, team, "invitation/accept")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await PostAsync(player, team, "invitation/accept")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await CodeOf(await PostAsync(player, team, "invitation/decline"), HttpStatusCode.Conflict)).ShouldBe("Teams.AlreadyMember");
    }

    [Fact]
    public async Task A_full_team_should_take_nobody()
    {
        var open = await NewTeamAsync("Everyone");
        var asks = await NewTeamAsync("ByRequest");
        var (asked, invited, late) = (await NewPlayerAsync("Asked"), await NewPlayerAsync("Invited"), await NewPlayerAsync("Late"));
        await JoinAsync(asked, asks);
        await InviteAsync(asks.Captain, asks, invited);
        await FillAsync(open, 16);
        await FillAsync(asks, 16);

        foreach (var response in new[]
                 {
                     await PostAsync(late, open, "join"), await PostAsync(late, asks, "join"),
                     await AnswerAsync(asks.Captain, asks, asked, "accept"), await PostAsync(invited, asks, "invitation/accept"),
                     await PostAsync(asks.Captain, asks, $"invitations/{late.Id}"),
                 })
        {
            (await CodeOf(response, HttpStatusCode.Conflict)).ShouldBe("Teams.TeamFull");
        }

        (await OpenJoinsAsync(asks)).ShouldBe(2, "the request and the invitation stay");
        (await Should.ThrowAsync<PostgresException>(() => AddMemberAsync(open, 17))).SqlState.ShouldBe("23514");
        (await Should.ThrowAsync<PostgresException>(() => AddMemberAsync(open, 16))).SqlState.ShouldBe("23505");
    }

    [Fact]
    public async Task Parallel_joins_should_never_make_a_seventeenth()
    {
        for (var round = 0; round < 5; round++)
        {
            var team = await NewTeamAsync("ByRequest");
            var players = new List<Player>();
            for (var i = 0; i < 9; i++)
            {
                players.Add(await NewPlayerAsync("Racer"));
                if (i % 3 == 0)
                {
                    await JoinAsync(players[i], team);
                }
                else if (i % 3 == 1)
                {
                    await InviteAsync(team.Captain, team, players[i]);
                }
            }

            await ExecuteAsync($"UPDATE teams.teams SET join_policy = 'Everyone' WHERE id = '{team.Id}'");
            await FillAsync(team, 15);

            // The last place: accepted requests, accepted invitations and plain joins at the same moment.
            var responses = await Task.WhenAll(players.Select((p, i) => (i % 3) switch
            {
                0 => AnswerAsync(team.Captain, team, p, "accept"),
                1 => PostAsync(p, team, "invitation/accept"),
                _ => PostAsync(p, team, "join"),
            }));

            responses.Count(r => r.IsSuccessStatusCode).ShouldBe(1);
            foreach (var refused in responses.Where(r => !r.IsSuccessStatusCode))
            {
                (await CodeOf(refused, HttpStatusCode.Conflict)).ShouldBe("Teams.TeamFull");
            }

            (await ScalarAsync("SELECT count(*) FROM teams.members WHERE team_id = @id", team.Id)).ShouldBe(16L);
        }
    }

    [Fact]
    public async Task A_request_against_an_invitation_should_make_one_member()
    {
        for (var round = 0; round < 10; round++)
        {
            var team = await NewTeamAsync("ByRequest");
            var player = await NewPlayerAsync("Both");

            var answers = await Task.WhenAll(JoinAsync(player, team), InviteAsync(team.Captain, team, player), JoinAsync(player, team));

            answers.ShouldContain("Member");
            (await MembershipAsync(player, team)).ShouldBe("Member");
            (await OpenJoinsAsync(team)).ShouldBe(0);
        }
    }

    // ---- roles ----

    [Fact]
    public async Task The_captain_should_hand_over_before_leaving()
    {
        var team = await NewTeamAsync();
        var next = await JoinedAsync(team, "Deputy");
        var player = await JoinedAsync(team, "Player");

        (await CodeOf(await PostAsync(team.Captain, team, "leave"), HttpStatusCode.Conflict)).ShouldBe("Teams.CaptainCannotLeave");
        (await CodeOf(await HandOverAsync(next, team, next), HttpStatusCode.Forbidden)).ShouldBe("Teams.NotAllowed");
        (await CodeOf(await HandOverAsync(NewUser(), team, team.Captain), HttpStatusCode.Forbidden)).ShouldBe("Teams.NotAllowed");
        (await CodeOf(await HandOverAsync(team.Captain, team, NewUser()), HttpStatusCode.NotFound)).ShouldBe("Teams.MemberNotFound");
        (await HandOverAsync(team.Captain, team, team.Captain)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await HandOverAsync(team.Captain, team, next)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await HandOverAsync(team.Captain, team, next)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await RolesAsync(player, team)).ShouldBe([(next.Id, "Captain"), (team.Captain.Id, "Player"), (player.Id, "Player")]);
        (await CodeOf(await HandOverAsync(team.Captain, team, player), HttpStatusCode.Forbidden)).ShouldBe("Teams.NotAllowed");

        (await PostAsync(team.Captain, team, "leave")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await PostAsync(team.Captain, team, "leave")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await MembershipAsync(team.Captain, team)).ShouldBe("None");
    }

    [Fact]
    public async Task Roles_and_removals_should_follow_the_rights()
    {
        var team = await NewTeamAsync();
        var deputy = await JoinedAsync(team, "Player");
        var player = await JoinedAsync(team, "Player");

        (await CodeOf(await SetRoleAsync(deputy, team, deputy, "Deputy"), HttpStatusCode.Forbidden)).ShouldBe("Teams.NotAllowed");
        (await SetRoleAsync(team.Captain, team, deputy, "Deputy")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await CodeOf(await SetRoleAsync(deputy, team, player, "Deputy"), HttpStatusCode.Forbidden)).ShouldBe("Teams.NotAllowed");
        (await CodeOf(await SetRoleAsync(team.Captain, team, player, "Captain"), HttpStatusCode.BadRequest)).ShouldBe("Validation.Role");
        (await CodeOf(await SetRoleAsync(team.Captain, team, team.Captain, "Player"), HttpStatusCode.Conflict)).ShouldBe("Teams.IsCaptain");
        (await CodeOf(await SetRoleAsync(team.Captain, team, NewUser(), "Deputy"), HttpStatusCode.NotFound)).ShouldBe("Teams.MemberNotFound");
        (await RolesAsync(player, team)).ShouldBe([(team.Captain.Id, "Captain"), (deputy.Id, "Deputy"), (player.Id, "Player")]);

        (await CodeOf(await RemoveAsync(player, team, deputy), HttpStatusCode.Forbidden)).ShouldBe("Teams.NotAllowed");
        (await CodeOf(await RemoveAsync(deputy, team, team.Captain), HttpStatusCode.Forbidden)).ShouldBe("Teams.NotAllowed");
        (await CodeOf(await RemoveAsync(team.Captain, team, team.Captain), HttpStatusCode.Conflict)).ShouldBe("Teams.IsCaptain");
        (await RemoveAsync(deputy, team, player)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await RemoveAsync(deputy, team, player)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SetRoleAsync(team.Captain, team, deputy, "Player")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await RemoveAsync(team.Captain, team, deputy)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await RolesAsync(player, team)).ShouldBe([(team.Captain.Id, "Captain")]);
    }

    [Fact]
    public async Task A_team_should_always_have_exactly_one_captain()
    {
        for (var round = 0; round < 10; round++)
        {
            var team = await NewTeamAsync();
            var (a, b) = (await JoinedAsync(team, "Player"), await JoinedAsync(team, "Deputy"));

            var responses = await Task.WhenAll(
                HandOverAsync(team.Captain, team, a), HandOverAsync(team.Captain, team, b), PostAsync(a, team, "leave"),
                RemoveAsync(team.Captain, team, b), PostAsync(team.Captain, team, "leave"));

            responses.ShouldAllBe(r => (int)r.StatusCode < 500);
            (await ScalarAsync("SELECT count(*) FROM teams.members WHERE team_id = @id AND role = 'Captain'", team.Id)).ShouldBe(1L);
        }
    }

    // ---- lists ----

    [Fact]
    public async Task My_teams_should_show_invitations_and_the_teams_I_lead_first()
    {
        var me = await NewPlayerAsync("Me");
        var joined = await NewTeamAsync("Everyone");
        await JoinAsync(me, joined);
        var led = await NewTeamAsync(captain: me);
        await RateAsync(led, 1600);
        List<Team> inviting = [];
        for (var i = 0; i < 2; i++)
        {
            _clock.Advance(TimeSpan.FromMinutes(1));
            inviting.Add(await NewTeamAsync());
            await InviteAsync(inviting[i].Captain, inviting[i], me);
        }

        await JoinAsync(me, await NewTeamAsync("ByRequest"));   // my own request is not an invitation

        var mine = await JsonOf(await me.Http.GetAsync($"{Url}/mine"));
        var teams = mine.GetProperty("teams").EnumerateArray().ToList();
        teams.Select(t => (t.GetProperty("id").GetGuid(), t.GetProperty("role").GetString()))
            .ShouldBe([(led.Id, "Captain"), (joined.Id, "Player")]);
        teams[0].GetProperty("rating").GetInt32().ShouldBe(1600);
        teams[0].GetProperty("place").GetInt32().ShouldBe((await ViewAsync(me, led)).GetProperty("place").GetInt32());
        ShouldBeNew(teams[1]);
        teams[1].GetProperty("memberCount").GetInt32().ShouldBe(2);
        mine.GetProperty("invitations").EnumerateArray().Select(i => i.GetProperty("teamId").GetGuid())
            .ShouldBe([inviting[1].Id, inviting[0].Id]);

        (await JsonOf(await NewUser().Http.GetAsync($"{Url}/mine"))).GetRawText().ShouldBe("""{"invitations":[],"teams":[]}""");
    }

    [Fact]
    public async Task Requests_should_be_paged_oldest_first()
    {
        var team = await NewTeamAsync("ByRequest");
        var askers = new List<Guid>();
        foreach (var minutes in new[] { 0, 1, 0, 1 })   // two at the same moment
        {
            _clock.Advance(TimeSpan.FromMinutes(minutes));
            var asker = await NewPlayerAsync("Asker");
            await JoinAsync(asker, team);
            askers.Add(asker.Id);
        }

        var ids = new List<Guid>();
        string? cursor = null;
        do
        {
            var page = await JsonOf(await team.Captain.Http.GetAsync(
                $"{Url}/{team.Id}/requests?pageSize=1{(cursor is null ? "" : $"&cursor={cursor}")}"));
            page.GetProperty("total").GetInt32().ShouldBe(4);
            ids.AddRange(page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()));
            cursor = page.GetProperty("nextCursor").GetString();
        }
        while (cursor is not null && ids.Count < 10);

        ids.ShouldBe(askers, ignoreOrder: true);
        (ids[0], ids[3]).ShouldBe((askers[0], askers[3]));
        (await CodeOf(await team.Captain.Http.GetAsync($"{Url}/{team.Id}/requests?cursor=abc"), HttpStatusCode.BadRequest)).ShouldBe("Validation.Cursor");
    }

    // ---- rating ----

    [Fact]
    public async Task The_rating_list_should_page_without_gaps_also_with_equal_ratings()
    {
        var district = Uri.EscapeDataString("Pirallahı");
        var ours = new List<Team>();
        foreach (var rating in new[] { 1500, 1700, 1500, 1500, 1600 })
        {
            ours.Add(await NewTeamAsync(district: "Pirallahı"));
            await RateAsync(ours[^1], rating);
        }

        var fresh = await NewTeamAsync(district: "Pirallahı");
        await RateAsync(fresh, 1900, matches: 4);
        var elsewhere = await NewTeamAsync(district: "Səbail", captain: ours[0].Captain);
        await RateAsync(elsewhere, 1650);

        var rows = new List<JsonElement>();
        string? cursor = null;
        do
        {
            var page = await JsonOf(await ours[0].Captain.Http.GetAsync(
                $"{Rating}?district={district}&pageSize=2{(cursor is null ? "" : $"&cursor={cursor}")}"));
            rows.AddRange(page.GetProperty("items").EnumerateArray());
            cursor = page.GetProperty("nextCursor").GetString();
            page.GetProperty("mine").GetProperty("id").GetGuid().ShouldBe(ours[0].Id);
        }
        while (cursor is not null && rows.Count < 100);

        rows.Select(r => r.GetProperty("place").GetInt32()).ShouldBe(Enumerable.Range(1, rows.Count));
        var ratings = rows.Select(r => r.GetProperty("rating").GetInt32()).ToList();
        ratings.ShouldBe(ratings.OrderDescending());
        var ids = rows.Select(r => r.GetProperty("id").GetGuid()).ToList();
        ids.Distinct().Count().ShouldBe(ids.Count);
        ours.ShouldAllBe(t => ids.Contains(t.Id));
        ids.ShouldNotContain(fresh.Id);
        ids.ShouldNotContain(elsewhere.Id);

        foreach (var team in ours)
        {
            var mine = (await JsonOf(await team.Captain.Http.GetAsync($"{Rating}?district={district}"))).GetProperty("mine");
            mine.GetProperty("place").GetInt32().ShouldBe(ids.IndexOf(team.Id) + 1);
        }

        (await JsonOf(await ours[0].Captain.Http.GetAsync(Rating))).GetProperty("mine").GetProperty("id").GetGuid()
            .ShouldBe(elsewhere.Id, "the best of my teams");
        (await JsonOf(await fresh.Captain.Http.GetAsync(Rating))).GetProperty("mine").ValueKind.ShouldBe(JsonValueKind.Null);
        (await CodeOf(await fresh.Captain.Http.GetAsync($"{Rating}?district=Baku"), HttpStatusCode.BadRequest)).ShouldBe("Validation.District");
        (await CodeOf(await fresh.Captain.Http.GetAsync($"{Rating}?cursor=abc"), HttpStatusCode.BadRequest)).ShouldBe("Validation.Cursor");
    }

    [Fact]
    public async Task The_record_and_the_month_should_come_from_the_log()
    {
        var team = await NewTeamAsync();
        await RateAsync(team, 1300, matches: 6);
        var month = BakuTime.MonthStart(_clock.GetUtcNow());
        string[] results = ["Loss", "Win", "Win", "Draw", "Loss", "Win"];
        for (var i = 0; i < results.Length; i++)
        {
            await ExecuteAsync($"""
                INSERT INTO teams.rating_changes (team_id, kind, match_id, result, delta, rating_after, k_factor, at)
                VALUES ('{team.Id}', 'Match', gen_random_uuid(), '{results[i]}', {i + 1}, 1300, 48, '{month.AddMinutes(i - 3):O}')
                """);
        }

        (await ViewAsync(team.Captain, team)).GetProperty("record").GetRawText()
            .ShouldBe("""{"matches":6,"wins":3,"draws":1,"losses":2,"last":["Win","Loss","Draw","Win","Win"]}""");
        (await JsonOf(await team.Captain.Http.GetAsync(Rating))).GetProperty("mine").GetProperty("monthChange").GetInt32()
            .ShouldBe(4 + 5 + 6);
    }

    [Theory]
    [InlineData("UPDATE teams.rating_changes SET delta = 1")]
    [InlineData("DELETE FROM teams.rating_changes")]
    [InlineData("TRUNCATE teams.rating_changes")]
    public async Task The_database_should_refuse_to_change_the_log(string sql) =>
        (await Should.ThrowAsync<PostgresException>(() => ExecuteAsync(sql))).Message.ShouldContain("append-only");

    [Fact]
    public async Task One_match_should_count_once_per_team()
    {
        var team = await NewTeamAsync();
        var insert = $"""
            INSERT INTO teams.rating_changes (team_id, kind, match_id, result, delta, rating_after, k_factor, at)
            VALUES ('{team.Id}', 'Match', '{Guid.NewGuid()}', 'Win', 5, 1205, 48, now())
            """;
        await ExecuteAsync(insert);
        (await Should.ThrowAsync<PostgresException>(() => ExecuteAsync(insert))).SqlState.ShouldBe("23505");
    }

    [Fact]
    public async Task Too_many_requests_should_be_stopped_per_player()
    {
        var team = await NewTeamAsync("ByRequest");
        var player = await NewPlayerAsync("Spam");
        for (var i = 0; i < 20; i++)
        {
            (await PostAsync(player, team, "join")).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        (await PostAsync(player, team, "join")).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await PostAsync(player, team, "leave")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    // ---- the facade for championships ----

    [Fact]
    public async Task A_card_should_name_the_captain_and_hide_the_rating_of_a_new_team()
    {
        var team = await NewTeamAsync();
        var deputy = await JoinedAsync(team, "Deputy");
        var player = await JoinedAsync(team, "Player");
        await RateAsync(team, 1333, matches: 4);

        var fresh = (await CardsAsync(q => q.GetTeamsOfCaptainAsync(team.Captain.Id, default))).ShouldHaveSingleItem();
        (fresh.Id, fresh.CaptainId, fresh.Rating, fresh.IsNew, fresh.RatingForOrder).ShouldBe((team.Id, team.Captain.Id, null, true, 1200));
        fresh.Players.ShouldBe([team.Captain.Id, deputy.Id, player.Id]);
        (await CardsAsync(q => q.GetTeamsOfCaptainAsync(deputy.Id, default))).ShouldBeEmpty();

        await RateAsync(team, 1333);
        (await HandOverAsync(team.Captain, team, player)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var cards = await CardsAsync(q => q.GetCardsAsync([team.Id, Guid.NewGuid()], default));
        var rated = cards.ShouldHaveSingleItem().Value;
        (rated.CaptainId, rated.Rating, rated.IsNew, rated.RatingForOrder).ShouldBe((player.Id, 1333, false, 1333));
        rated.Players[0].ShouldBe(player.Id);
    }

    private async Task<T> CardsAsync<T>(Func<ITeamsQueries, Task<T>> read)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await read(scope.ServiceProvider.GetRequiredService<ITeamsQueries>());
    }

    // ---- helpers ----

    private sealed record Player(Guid Id, HttpClient Http);

    private sealed record Team(Guid Id, Player Captain);

    private static string Letters() =>
        string.Concat(Guid.NewGuid().ToString("N")[..20].Select(c => (char)('a' + Convert.ToInt32(c.ToString(), 16))));

    private static string NewName(string prefix = "Team") => $"{prefix} {Letters()}";

    private Player NewUser()
    {
        var id = Guid.NewGuid();
        return new Player(id, _factory.ClientFor(id, Roles.Player));
    }

    private async Task<Player> NewPlayerAsync(string name)
    {
        var player = NewUser();
        (await player.Http.PostAsJsonAsync(
            "/api/v1/players/me", new { name, position = "Forward", district = "Yasamal", experience = "Regular" }))
            .StatusCode.ShouldBe(HttpStatusCode.Created);
        return player;
    }

    private async Task<Team> NewTeamAsync(string joinPolicy = "ByRequest", string district = "Yasamal", Player? captain = null)
    {
        captain ??= await NewPlayerAsync("Captain");
        var response = await CreateAsync(captain, NewName(), district: district, joinPolicy: joinPolicy);
        return new Team((await JsonOf(response)).GetProperty("id").GetGuid(), captain);
    }

    /// <summary>A new player who is already in the team.</summary>
    private async Task<Player> JoinedAsync(Team team, string role)
    {
        var player = await NewPlayerAsync(role);
        _clock.Advance(TimeSpan.FromSeconds(1));   // lists are ordered by the time of joining
        await InviteAsync(team.Captain, team, player);
        (await JoinAsync(player, team)).ShouldBe("Member");
        if (role != "Player")
        {
            (await SetRoleAsync(team.Captain, team, player, role)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        return player;
    }

    private static Task<HttpResponseMessage> CreateAsync(
        Player player, string name, string district = "Yasamal", string format = "5x5", string joinPolicy = "ByRequest", Guid? requestId = null) =>
        player.Http.PostAsJsonAsync(Url, new { requestId = requestId ?? Guid.NewGuid(), name, district, format, joinPolicy });

    private static Task<HttpResponseMessage> PutAsync(Player player, Team team, string name) =>
        player.Http.PutAsJsonAsync($"{Url}/{team.Id}", new { name, district = "Nəsimi", format = "7x7", joinPolicy = "ByInvitation" });

    private static Task<HttpResponseMessage> UploadAsync(Player player, Team team, byte[] content)
    {
        var part = new ByteArrayContent(content);
        part.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return player.Http.PutAsync($"{Url}/{team.Id}/logo", new MultipartFormDataContent { { part, "file", "logo.png" } });
    }

    private static byte[] Png(int width, int height)
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, .. "IHDR"u8, .. new byte[100]];
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20), height);
        return png;
    }

    private static Task<HttpResponseMessage> PostAsync(Player player, Team team, string action) =>
        player.Http.PostAsync($"{Url}/{team.Id}/{action}", content: null);

    private static Task<HttpResponseMessage> AnswerAsync(Player player, Team team, Player asker, string answer) =>
        PostAsync(player, team, $"requests/{asker.Id}/{answer}");

    private static async Task<string?> JoinAsync(Player player, Team team) =>
        (await JsonOf(await PostAsync(player, team, "join"))).GetProperty("membership").GetString();

    private static async Task<string?> InviteAsync(Player from, Team team, Player player) =>
        (await JsonOf(await PostAsync(from, team, $"invitations/{player.Id}"))).GetProperty("membership").GetString();

    private static Task<HttpResponseMessage> HandOverAsync(Player from, Team team, Player to) =>
        from.Http.PutAsJsonAsync($"{Url}/{team.Id}/captain", new { playerId = to.Id });

    private static Task<HttpResponseMessage> SetRoleAsync(Player from, Team team, Player member, string role) =>
        from.Http.PutAsJsonAsync($"{Url}/{team.Id}/members/{member.Id}/role", new { role });

    private static Task<HttpResponseMessage> RemoveAsync(Player from, Team team, Player member) =>
        from.Http.DeleteAsync($"{Url}/{team.Id}/members/{member.Id}");

    private static async Task<JsonElement> ViewAsync(Player player, Team team) =>
        await JsonOf(await player.Http.GetAsync($"{Url}/{team.Id}"));

    private static async Task<JsonElement> MeAsync(Player player, Team team) => (await ViewAsync(player, team)).GetProperty("me");

    private static async Task<string?> MembershipAsync(Player player, Team team) =>
        (await MeAsync(player, team)).GetProperty("membership").GetString();

    private static async Task<List<(Guid, string?)>> RolesAsync(Player player, Team team) =>
        [.. (await ViewAsync(player, team)).GetProperty("members").EnumerateArray()
            .Select(m => (m.GetProperty("id").GetGuid(), m.GetProperty("role").GetString()))];

    private static void ShouldBeNew(JsonElement team)
    {
        team.GetProperty("isNew").GetBoolean().ShouldBeTrue();
        team.GetProperty("rating").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
    {
        response.IsSuccessStatusCode.ShouldBeTrue($"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<string?> CodeOf(HttpResponseMessage response, HttpStatusCode status)
    {
        response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();
    }

    private Task RateAsync(Team team, int rating, int matches = 5) =>
        ExecuteAsync($"UPDATE teams.teams SET rating = {rating}, rated_matches = {matches} WHERE id = '{team.Id}'");

    /// <summary>Members without profiles, up to this many: enough where nobody opens the page of the team.</summary>
    private async Task FillAsync(Team team, int count)
    {
        for (var place = 2; place <= count; place++)
        {
            await AddMemberAsync(team, place);
        }
    }

    private Task AddMemberAsync(Team team, int place) => ExecuteAsync($"""
        INSERT INTO teams.members (team_id, player_id, place, role, joined_at)
        VALUES ('{team.Id}', gen_random_uuid(), {place}, 'Player', now())
        """);

    private async Task<long> OpenJoinsAsync(Team team) =>
        (long)(await ScalarAsync("SELECT count(*) FROM teams.open_joins WHERE team_id = @id", team.Id))!;

    private async Task<object?> ScalarAsync(string sql, Guid id)
    {
        await using var command = postgres.DataSource.CreateCommand(sql);
        command.Parameters.AddWithValue("id", id);
        return await command.ExecuteScalarAsync();
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var command = postgres.DataSource.CreateCommand(sql);
        await command.ExecuteNonQueryAsync();
    }
}
