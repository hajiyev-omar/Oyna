using System.Net;
using Shouldly;
using static IntegrationTests.Championships.ChampionshipHarness;
using static IntegrationTests.Matches.MatchHarness;

namespace IntegrationTests.Championships;

/// <summary>Two people at the same moment. Teams are used again in every round: championships do not share anything.</summary>
[Collection(PostgresCollection.Name)]
public sealed class ChampionshipRaceTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const int Rounds = 10;

    private readonly ChampionshipHarness _harness = new(postgres);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _harness.DisposeAsync();

    [Fact]
    public async Task One_player_should_get_into_one_squad()
    {
        var a = await _harness.TeamAsync(players: 6);
        var shared = a.Players[4];
        TestTeam[] teams = [a, await _harness.TeamAsync(5, shared: [shared]), await _harness.TeamAsync(5, shared: [shared])];
        for (var round = 0; round < Rounds; round++)
        {
            var id = await _harness.PublishedAsync();

            var answers = await Task.WhenAll(teams.Select(async t =>
                await CodeOf(await PostApplicationAsync(t, id, [.. t.Players.Where(p => p != shared).Take(4), shared]))));

            answers.ShouldBe(["Created", "Championships.PlayerTaken", "Championships.PlayerTaken"], ignoreOrder: true);
            (await _harness.ScalarAsync<long>(
                    $"SELECT count(*) FROM championships.squad_players WHERE championship_id = '{id}' AND player_id = '{shared}'"))
                .ShouldBe(1);
        }
    }

    [Fact]
    public async Task The_last_place_should_go_to_one_team()
    {
        var teams = await TeamsAsync(5);
        for (var round = 0; round < Rounds; round++)
        {
            var id = await _harness.PublishedAsync(("system", "League"), ("places", 3));
            var applications = new List<Guid>();
            foreach (var team in teams)
            {
                applications.Add(await ApplyAsync(team, id));
            }

            await _harness.ApproveAsync(id, applications[0]);
            await _harness.ApproveAsync(id, applications[1]);

            var answers = await Task.WhenAll(applications.Skip(2).Select(async a => await CodeOf(await _harness.ApproveAsync(id, a))));

            answers.ShouldBe(["NoContent", "Championships.Full", "Championships.Full"], ignoreOrder: true);
            TextOf(await _harness.AdminViewAsync(id), "teams").ShouldBe("3");
        }
    }

    [Fact]
    public async Task Two_admins_with_one_application_should_leave_one_outcome()
    {
        var team = await _harness.TeamAsync();
        for (var round = 0; round < Rounds; round++)
        {
            var id = await _harness.PublishedAsync();
            var application = await ApplyAsync(team, id);

            var approving = _harness.ApproveAsync(id, application);
            var rejecting = _harness.RejectAsync(id, application);
            var approved = await CodeOf(await approving);

            // An approved application can still be rejected, a rejected one cannot be approved.
            (await CodeOf(await rejecting)).ShouldBe("NoContent");
            approved.ShouldBeOneOf("NoContent", "Championships.ApplicationDecided");
            var view = await _harness.ApplicationAsync(id, application);
            (TextOf(view, "status"), TextOf(view, "place")).ShouldBe(("Rejected", string.Empty));
            (await _harness.LogAsync(id)).ShouldBe(
                "DraftCreated Published" + (approved == "NoContent" ? " ApplicationApproved" : string.Empty) + " ApplicationRejected");
        }
    }

    [Fact]
    public async Task A_withdrawal_against_an_approval_should_leave_one_outcome()
    {
        var team = await _harness.TeamAsync();
        for (var round = 0; round < Rounds; round++)
        {
            var id = await _harness.PublishedAsync();
            var application = await ApplyAsync(team, id);

            var approving = _harness.ApproveAsync(id, application);
            var withdrawing = WithdrawAsync(team, id, application);
            string[] answers = [await CodeOf(await approving), await CodeOf(await withdrawing)];

            answers.ShouldBe(["NoContent", "Championships.ApplicationDecided"], ignoreOrder: true);
            TextOf(await _harness.ApplicationAsync(id, application), "status").ShouldBe(answers[0] == "NoContent" ? "Approved" : "Withdrawn");
        }
    }

    [Fact]
    public async Task Applying_against_closing_should_not_leave_an_application_after_the_groups()
    {
        var teams = await TeamsAsync(4);
        for (var round = 0; round < Rounds; round++)
        {
            var id = await _harness.PublishedAsync(("system", "League"), ("places", 8));
            foreach (var team in teams.Take(3))
            {
                await _harness.ApproveAsync(id, await ApplyAsync(team, id));
            }

            var applying = PostApplicationAsync(teams[3], id);
            await JsonOf(await _harness.DoAsync(id, "close"));
            var grouping = await CodeOf(await _harness.DoAsync(id, "groups"));

            var applied = await CodeOf(await applying);
            (applied, grouping).ShouldBeOneOf(
                ("Created", "Championships.ApplicationsWaiting"), ("Championships.RegistrationClosed", "OK"));
        }
    }

    [Fact]
    public async Task Parallel_repeats_should_make_one_application()
    {
        var team = await _harness.TeamAsync();
        for (var round = 0; round < 5; round++)
        {
            var (id, requestId) = (await _harness.PublishedAsync(), Guid.NewGuid());

            var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => PostApplicationAsync(team, id, requestId: requestId)));

            answers.Count(a => a.StatusCode == HttpStatusCode.Created).ShouldBe(1);
            answers.Count(a => a.StatusCode == HttpStatusCode.OK).ShouldBe(5);
            (await Task.WhenAll(answers.Select(JsonOf))).Select(IdOf).Distinct().Count().ShouldBe(1);
        }
    }

    [Fact]
    public async Task One_request_id_for_two_championships_at_once_should_apply_to_one()
    {
        var team = await _harness.TeamAsync();
        for (var round = 0; round < 5; round++)
        {
            var requestId = Guid.NewGuid();
            Guid[] ids = [await _harness.PublishedAsync(), await _harness.PublishedAsync()];

            var answers = await Task.WhenAll(ids.Select(async id => await CodeOf(await PostApplicationAsync(team, id, requestId: requestId))));

            answers.ShouldBe(["Created", "Championships.RequestIdReused"], ignoreOrder: true);
        }
    }

    private async Task<List<TestTeam>> TeamsAsync(int count)
    {
        var teams = new List<TestTeam>();
        for (var i = 0; i < count; i++)
        {
            teams.Add(await _harness.TeamAsync());
        }

        return teams;
    }
}
