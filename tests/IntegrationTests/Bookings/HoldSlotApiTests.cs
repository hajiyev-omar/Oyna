using Common.Identity;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Fields.Contracts;
using Shouldly;

namespace IntegrationTests.Bookings;

/// <summary>HTTP contract of POST /api/v1/bookings/holds. One host per test; every test uses its own users.</summary>
[Collection(PostgresCollection.Name)]
public sealed class HoldSlotApiTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Url = "/api/v1/bookings/holds";

    private readonly ApiFactory _factory = new(postgres);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private static DateTimeOffset Start => DateTimeOffset.UtcNow.AddDays(2);

    private static object Body(Guid requestId, Guid fieldId, DateTimeOffset start, DateTimeOffset? end = null) =>
        new { requestId, fieldId, startsAt = start, endsAt = end ?? start.AddHours(1) };

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    [Fact]
    public async Task Post_should_return_201_with_the_hold_for_a_free_slot()
    {
        var client = _factory.ClientFor(Guid.NewGuid(), Roles.Player);
        var start = Start;

        var response = await client.PostAsJsonAsync(Url, Body(Guid.NewGuid(), Guid.NewGuid(), start));

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var json = await JsonOf(response);
        json.GetProperty("status").GetString().ShouldBe("Held");
        json.GetProperty("priceMinor").GetInt64().ShouldBe(6000);
        json.GetProperty("bookingId").GetGuid().ShouldNotBe(Guid.Empty);
        json.GetProperty("holdExpiresAt").GetDateTimeOffset().ShouldBeGreaterThan(DateTimeOffset.UtcNow);
        json.GetProperty("serverTime").GetDateTimeOffset().ShouldBeInRange(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1));
        json.TryGetProperty("replayed", out _).ShouldBeFalse("the replay flag is not part of the contract");
    }

    [Fact]
    public async Task Post_should_return_200_with_the_same_body_when_the_request_is_repeated()
    {
        var client = _factory.ClientFor(Guid.NewGuid(), Roles.Player);
        var body = Body(Guid.NewGuid(), Guid.NewGuid(), Start);

        var first = await client.PostAsJsonAsync(Url, body);
        var second = await client.PostAsJsonAsync(Url, body);

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await JsonOf(second)).GetProperty("bookingId").GetGuid().ShouldBe((await JsonOf(first)).GetProperty("bookingId").GetGuid());
    }

    [Fact]
    public async Task Post_should_return_409_when_the_request_id_is_reused_with_another_payload()
    {
        var client = _factory.ClientFor(Guid.NewGuid(), Roles.Player);
        var request = Guid.NewGuid();
        var field = Guid.NewGuid();
        await client.PostAsJsonAsync(Url, Body(request, field, Start));

        var response = await client.PostAsJsonAsync(Url, Body(request, field, Start.AddHours(5)));

        await AssertProblem(response, HttpStatusCode.Conflict, "Bookings.RequestPayloadMismatch");
    }

    [Fact]
    public async Task Post_should_return_409_slot_taken_for_a_second_player()
    {
        var field = Guid.NewGuid();
        var start = Start;
        await _factory.ClientFor(Guid.NewGuid(), Roles.Player).PostAsJsonAsync(Url, Body(Guid.NewGuid(), field, start));

        var response = await _factory.ClientFor(Guid.NewGuid(), Roles.Player).PostAsJsonAsync(Url, Body(Guid.NewGuid(), field, start));

        await AssertProblem(response, HttpStatusCode.Conflict, "Bookings.SlotTaken");
    }

    [Fact]
    public async Task Post_should_return_409_when_the_player_already_holds_a_slot()
    {
        var client = _factory.ClientFor(Guid.NewGuid(), Roles.Player);
        await client.PostAsJsonAsync(Url, Body(Guid.NewGuid(), Guid.NewGuid(), Start));

        var response = await client.PostAsJsonAsync(Url, Body(Guid.NewGuid(), Guid.NewGuid(), Start.AddHours(5)));

        await AssertProblem(response, HttpStatusCode.Conflict, "Bookings.HoldAlreadyActive");
    }

    [Fact]
    public async Task Post_should_return_400_for_a_slot_closer_than_min_lead()
    {
        var client = _factory.ClientFor(Guid.NewGuid(), Roles.Player);

        var response = await client.PostAsJsonAsync(Url, Body(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(30)));

        await AssertProblem(response, HttpStatusCode.BadRequest, "Bookings.TooCloseToStart");
    }

    [Fact]
    public async Task Post_should_return_400_with_a_validation_code_when_the_period_is_not_positive()
    {
        var client = _factory.ClientFor(Guid.NewGuid(), Roles.Player);
        var start = Start;

        var response = await client.PostAsJsonAsync(Url, Body(Guid.NewGuid(), Guid.NewGuid(), start, start));

        await AssertProblem(response, HttpStatusCode.BadRequest, "Validation.EndsAt");
    }

    [Fact]
    public async Task Post_should_return_404_when_the_field_does_not_exist()
    {
        _factory.Fields.Status = SlotQuoteStatus.FieldNotFound;
        var client = _factory.ClientFor(Guid.NewGuid(), Roles.Player);

        var response = await client.PostAsJsonAsync(Url, Body(Guid.NewGuid(), Guid.NewGuid(), Start));

        await AssertProblem(response, HttpStatusCode.NotFound, "Bookings.FieldNotFound");
    }

    [Fact]
    public async Task An_unexpected_failure_should_be_a_500_problem_without_the_exception_text()
    {
        _factory.Fields.Failure = new InvalidOperationException("secret connection detail");
        var client = _factory.ClientFor(Guid.NewGuid(), Roles.Player);

        var response = await client.PostAsJsonAsync(Url, Body(Guid.NewGuid(), Guid.NewGuid(), Start));

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        (await response.Content.ReadAsStringAsync()).ShouldNotContain("secret connection detail");
    }

    // ---- who may call ----

    [Fact]
    public async Task Post_should_return_401_without_a_token()
    {
        var response = await _factory.ClientFor(null).PostAsJsonAsync(Url, Body(Guid.NewGuid(), Guid.NewGuid(), Start));

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Post_should_return_403_for_a_user_without_the_player_role()
    {
        var response = await _factory.ClientFor(Guid.NewGuid(), Roles.Owner).PostAsJsonAsync(Url, Body(Guid.NewGuid(), Guid.NewGuid(), Start));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // ---- rate limit ----

    [Fact]
    public async Task Post_should_return_429_after_five_requests_a_minute_from_one_player_without_affecting_others()
    {
        var limited = _factory.ClientFor(Guid.NewGuid(), Roles.Player);   // a user of this test only
        var body = Body(Guid.NewGuid(), Guid.NewGuid(), Start);

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 6; i++)
        {
            statuses.Add((await limited.PostAsJsonAsync(Url, body)).StatusCode);   // repeats of one request: 201, then 200s
        }

        statuses.Take(5).ShouldAllBe(s => s == HttpStatusCode.Created || s == HttpStatusCode.OK);
        statuses[5].ShouldBe(HttpStatusCode.TooManyRequests);

        var other = _factory.ClientFor(Guid.NewGuid(), Roles.Player);
        (await other.PostAsJsonAsync(Url, Body(Guid.NewGuid(), Guid.NewGuid(), Start))).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    // ---- startup ----

    [Fact]
    public void The_host_should_refuse_to_start_when_min_lead_is_not_greater_than_the_late_collection_window()
    {
        using var broken = new ApiFactory(postgres, new() { ["Bookings:MinLeadMinutes"] = "20", ["Bookings:LateCollectionMinutes"] = "30" });

        var failure = Should.Throw<Exception>(() => broken.CreateClient());

        failure.ToString().ShouldContain("MinLeadMinutes");
    }

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        var json = await JsonOf(response);
        json.GetProperty("code").GetString().ShouldBe(code);
    }
}
