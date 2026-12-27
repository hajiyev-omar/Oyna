using System.Net;
using System.Reflection;
using System.Text.Json;
using Api.Dashboard;
using Bookings.Contracts;
using Common.Identity;
using Community.Contracts;
using Companies.Contracts;
using Companies.Data;
using Companies.Domain;
using Fields.Contracts;
using Fields.Data;
using Fields.Domain;
using Identity.Contracts;
using IntegrationTests.Bookings;
using Matches.Contracts;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using static IntegrationTests.Api.DashboardData;

namespace IntegrationTests.Api;

/// <summary>HTTP contract of docs/api/dashboard.yaml over the real Api and the real database, on a day of its own.</summary>
[Collection(PostgresCollection.Name)]
public sealed class DashboardApiTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Url = "/api/v1/admin/dashboard";
    private static readonly string[] Sections = ["bookings", "fields", "companies", "disputes", "forum", "sms"];

    private readonly FakeTimeProvider _clock = new(Baku("2046-10-14 15:00"));
    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres, clock: _clock, realFields: true);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task Only_an_admin_should_get_in()
    {
        (await _factory.CreateClient().GetAsync(Url)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await _factory.ClientFor(Guid.NewGuid(), Roles.Player, Roles.Owner, Roles.Staff, Roles.CompanyHr).GetAsync(Url))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_numbers_should_be_those_of_the_day_and_the_month()
    {
        await postgres.BookAsync("2046-10-14 10:00", "Completed", price: 6000);
        await postgres.BookAsync("2046-10-14 22:00", "Confirmed", price: 6000);
        await postgres.BookAsync("2046-10-31 22:00", "Confirmed", price: 3000);
        await postgres.BookAsync("2046-10-07 20:00", "Completed", price: 5000);
        await postgres.BookAsync("2046-09-20 20:00", "Completed", price: 16000);

        var answer = await ReadAsync(_factory.ClientFor(Guid.NewGuid(), Roles.Admin));

        answer.EnumerateObject().Select(p => p.Name).ShouldBe(["serverTime", "today", .. Sections]);
        answer.GetProperty("serverTime").GetDateTimeOffset().ShouldBe(_clock.GetUtcNow());
        answer.GetProperty("today").GetString().ShouldBe("2046-10-14");
        var bookings = answer.GetProperty("bookings");
        bookings.GetProperty("today").GetInt32().ShouldBe(2);
        bookings.GetProperty("todayChangePercent").GetInt32().ShouldBe(100);
        bookings.GetProperty("monthTurnoverMinor").GetInt64().ShouldBe(20000);
        bookings.GetProperty("turnoverChangePercent").GetInt32().ShouldBe(25);
        var days = bookings.GetProperty("days").EnumerateArray()
            .Select(d => (d.GetProperty("date").GetString(), d.GetProperty("count").GetInt32())).ToList();
        days.Count.ShouldBe(14);
        days.Where(d => d.Item2 > 0).ShouldBe([("2046-10-07", 1), ("2046-10-14", 2)]);
        (answer.GetProperty("sms").GetProperty("sent").GetInt32(), answer.GetProperty("sms").GetProperty("confirmed").GetInt32())
            .ShouldBe((0, 0));
    }

    [Fact]
    public async Task The_waiting_numbers_should_be_the_totals_of_the_lists()
    {
        await using var scope = postgres.Services.CreateAsyncScope();
        var fields = scope.ServiceProvider.GetRequiredService<FieldsDbContext>();
        var companies = scope.ServiceProvider.GetRequiredService<CompaniesDbContext>();
        var field = FieldApplication.Start(Guid.NewGuid(), Guid.NewGuid(), DashboardNumbersTests.Form, DateTimeOffset.UtcNow);
        var company = CompanyApplication.Start(Guid.NewGuid(), Guid.NewGuid(), new CompanyForm("Test MMC"), DateTimeOffset.UtcNow);
        field.Submit(DateTimeOffset.UtcNow);
        company.Submit(DateTimeOffset.UtcNow);
        fields.Applications.Add(field);
        companies.Applications.Add(company);
        await fields.SaveChangesAsync();
        await companies.SaveChangesAsync();
        try
        {
            var admin = _factory.ClientFor(Guid.NewGuid(), Roles.Admin);
            var answer = await ReadAsync(admin);

            var waitingFields = answer.GetProperty("fields").GetProperty("waitingApplications").GetInt32();
            waitingFields.ShouldBeGreaterThan(0);
            waitingFields.ShouldBe(await NumberAsync("field-applications?tab=New", "total"));
            var waitingCompanies = answer.GetProperty("companies").GetProperty("waitingApplications").GetInt32();
            waitingCompanies.ShouldBeGreaterThan(0);
            waitingCompanies.ShouldBe(await NumberAsync("company-applications", "waitingTotal"));
            answer.GetProperty("disputes").GetProperty("open").GetInt32().ShouldBe(await NumberAsync("disputes", "openCount"));
            answer.GetProperty("forum").GetProperty("openComplaints").GetInt32().ShouldBe(await NumberAsync("forum/complaints", "openComplaints"));
            answer.GetProperty("fields").GetProperty("active").GetInt32()
                .ShouldBe(await NumberAsync("complexes?status=Active", "fieldTotal"));

            async Task<int> NumberAsync(string list, string name) =>
                (await JsonOf(await admin.GetAsync($"/api/v1/admin/{list}"))).GetProperty(name).GetInt32();
        }
        finally
        {
            fields.Applications.Remove(field);
            companies.Applications.Remove(company);
            await fields.SaveChangesAsync();
            await companies.SaveChangesAsync();
        }
    }

    [Theory]
    [InlineData(typeof(IBookingsQueries), "bookings")]
    [InlineData(typeof(IFieldsQueries), "fields")]
    [InlineData(typeof(ICompaniesQueries), "companies")]
    [InlineData(typeof(IMatchesQueries), "disputes")]
    [InlineData(typeof(ICommunityQueries), "forum")]
    [InlineData(typeof(IIdentityQueries), "sms")]
    public async Task A_broken_module_should_lose_only_its_own_section(Type facade, string section)
    {
        var broken = DispatchProxy.Create(facade, typeof(Broken));

        (await NullSectionsAsync(facade, broken)).ShouldBe([section]);
    }

    [Fact]
    public async Task A_slow_module_should_be_left_out_after_the_limit() =>
        (await NullSectionsAsync(typeof(ICompaniesQueries), new SlowCompanies()).WaitAsync(TimeSpan.FromSeconds(20))).ShouldBe(["companies"]);

    [Theory]
    [InlineData(109, 100, 9)]
    [InlineData(50, 200, -75)]
    [InlineData(0, 3, -100)]
    [InlineData(5, 5, 0)]
    [InlineData(2010, 2000, 1)]
    [InlineData(1990, 2000, -1)]
    [InlineData(7, 0, null)]
    [InlineData(0, 0, null)]
    public void A_change_should_be_a_whole_percent_or_nothing(long now, long before, int? percent) =>
        GetDashboard.ChangePercent(now, before).ShouldBe(percent);

    // ---- helpers ----

    /// <summary>Must not be sealed: the proxy derives from it.</summary>
    internal class Broken : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => throw new InvalidOperationException("Broken by the test");
    }

    private sealed class SlowCompanies : ICompaniesQueries
    {
        public async Task<int> CountWaitingApplicationsAsync(CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
    }

    private async Task<List<string>> NullSectionsAsync(Type facade, object instead)
    {
        await using var factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton(facade, instead)));
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, Guid.NewGuid().ToString());
        client.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, Roles.Admin);

        var answer = await ReadAsync(client);
        return [.. Sections.Where(s => answer.GetProperty(s).ValueKind == JsonValueKind.Null)];
    }

    private static async Task<JsonElement> ReadAsync(HttpClient client) => await JsonOf(await client.GetAsync(Url));

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
    }
}
