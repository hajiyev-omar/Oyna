using Bookings.Contracts;
using Companies.Contracts;
using Companies.Data;
using Companies.Domain;
using Fields.Contracts;
using Fields.Data;
using Fields.Domain;
using Identity.Contracts;
using Identity.Data;
using Identity.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using AdminAction = Fields.Domain.AdminAction;
using AdminActionType = Fields.Domain.AdminActionType;

namespace IntegrationTests.Api;

/// <summary>
/// What each module answers for the dashboard: docs/api/dashboard.yaml. The database is shared, so bookings and codes live in
/// far years and complexes and applications in a transaction that is rolled back.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class DashboardNumbersTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Only_confirmed_and_played_bookings_should_count_on_the_Baku_day_of_the_start()
    {
        await BookAsync("2041-03-31 00:00", "Completed");
        await BookAsync("2041-03-31 23:30", "Confirmed");
        await BookAsync("2041-03-30 23:30", "Completed");
        await BookAsync("2041-04-01 00:00", "Confirmed");
        foreach (var status in new[] { "Held", "Expired", "Cancelled", "OwnerBlock" })
        {
            await BookAsync("2041-03-31 20:00", status);
        }

        var stats = await BookingsAsync("2041-03-31 12:00");

        stats.Days.Select(d => d.Date.Day).ShouldBe(Enumerable.Range(1, 31));
        stats.Days.Where(d => d.Count > 0).Select(d => (d.Date.Day, d.Count)).ShouldBe([(30, 1), (31, 2)]);
        stats.TurnoverMinor.ShouldBe(3000);
    }

    [Fact]
    public async Task Last_week_should_count_as_it_was_booked_a_week_ago()
    {
        await BookAsync("2042-05-07 21:00", "Completed", made: "2042-05-07 15:00");
        await BookAsync("2042-05-07 22:00", "Completed", made: "2042-05-07 15:01");
        await BookAsync("2042-05-07 10:00", "Cancelled", made: "2042-05-06 10:00");
        await BookAsync("2042-05-08 10:00", "Completed", made: "2042-05-06 10:00");

        var stats = await BookingsAsync("2042-05-14 15:00");

        stats.TodayBefore.ShouldBe(1);
        stats.Days.Count.ShouldBe(14);
        stats.Days[6].ShouldBe(new DayBookings(new DateOnly(2042, 5, 7), 2));
        stats.Days[^1].Count.ShouldBe(0);
    }

    /// <summary>31 March compares with 28 February: the month before was shorter.</summary>
    [Fact]
    public async Task Turnover_should_be_the_whole_month_against_the_month_before_as_it_was_booked()
    {
        await BookAsync("2043-03-01 00:00", "Completed", price: 100);
        await BookAsync("2043-03-31 23:30", "Confirmed", price: 200);
        await BookAsync("2043-04-01 00:00", "Confirmed", price: 5000);
        await BookAsync("2043-02-01 00:00", "Completed", made: "2043-01-30 10:00", price: 10);
        await BookAsync("2043-02-28 23:00", "Completed", made: "2043-02-28 09:00", price: 20);
        await BookAsync("2043-02-28 22:00", "Completed", made: "2043-02-28 09:01", price: 7000);
        await BookAsync("2043-01-31 23:30", "Completed", made: "2043-01-30 10:00", price: 9000);

        var end = await BookingsAsync("2043-03-31 09:00");
        var start = await BookingsAsync("2043-03-01 00:30");

        (end.TurnoverMinor, end.TurnoverBefore).ShouldBe((300, 30));
        (start.TurnoverMinor, start.TurnoverBefore).ShouldBe((300, 10));
        start.Days.ShouldBe([new DayBookings(new DateOnly(2043, 3, 1), 1)]);
    }

    [Fact]
    public async Task Active_fields_should_be_counted_now_and_a_month_ago_by_the_log()
    {
        await using var scope = postgres.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FieldsDbContext>();
        var facade = scope.ServiceProvider.GetRequiredService<IFieldsQueries>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var now = Baku("2044-08-20 12:00");
        var before = await facade.GetStatsAsync(now, CancellationToken.None);

        Add(createdDaysAgo: 60);
        Add(createdDaysAgo: 10);
        Add(createdDaysAgo: 60, new Hiding(DaysAgo: 40, Days: null, ShownDaysAgo: 20));
        Add(createdDaysAgo: 60, new Hiding(DaysAgo: 35, Days: 7));
        Add(createdDaysAgo: 60, new Hiding(DaysAgo: 40, Days: 3));
        Add(createdDaysAgo: 60, new Hiding(DaysAgo: 10, Days: null));
        db.Applications.Add(FieldApplication.Start(Guid.NewGuid(), Guid.NewGuid(), Form, now));
        var sent = FieldApplication.Start(Guid.NewGuid(), Guid.NewGuid(), Form, now);
        sent.Submit(now);
        db.Applications.Add(sent);
        await db.SaveChangesAsync();
        var after = await facade.GetStatsAsync(now, CancellationToken.None);

        // Two fields each. Now: all but the last. A month (31 days) ago: the 1st, the 5th and the last.
        (after.Active - before.Active).ShouldBe(10);
        (after.ActiveBefore - before.ActiveBefore).ShouldBe(6);
        (after.WaitingApplications - before.WaitingApplications).ShouldBe(1);

        void Add(int createdDaysAgo, Hiding? hiding = null)
        {
            var complex = Complex.Create(Guid.NewGuid(), Guid.NewGuid(), null, Form, now.AddDays(-createdDaysAgo));
            db.Complexes.Add(complex);
            if (hiding is null)
            {
                return;
            }

            var at = now.AddDays(-hiding.DaysAgo);
            DateTimeOffset? until = hiding.Days is { } days ? at.AddDays(days) : null;
            complex.Hide("Test", until, at);
            db.AdminActions.Add(Log(complex.Id, AdminActionType.ComplexHidden, at, until));
            if (hiding.ShownDaysAgo is { } shown)
            {
                complex.Show();
                db.AdminActions.Add(Log(complex.Id, AdminActionType.ComplexShown, now.AddDays(-shown), null));
            }
        }

        static AdminAction Log(Guid complexId, AdminActionType action, DateTimeOffset at, DateTimeOffset? until) => new()
        {
            Id = Guid.NewGuid(), AdminId = Guid.NewGuid(), Action = action, ComplexId = complexId, Reason = "Test", HiddenUntil = until, At = at,
        };
    }

    [Fact]
    public async Task Only_sent_company_applications_should_wait()
    {
        await using var scope = postgres.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CompaniesDbContext>();
        var facade = scope.ServiceProvider.GetRequiredService<ICompaniesQueries>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var now = DateTimeOffset.UtcNow;
        var before = await facade.CountWaitingApplicationsAsync(CancellationToken.None);

        var form = new CompanyForm("Test MMC", "1400000001", "test.az", "Test HR", "HR", "hr@test.az");
        var draft = CompanyApplication.Start(Guid.NewGuid(), Guid.NewGuid(), form, now);
        var sent = CompanyApplication.Start(Guid.NewGuid(), Guid.NewGuid(), form, now);
        sent.Submit(now);
        db.Applications.AddRange(draft, sent);
        await db.SaveChangesAsync();

        (await facade.CountWaitingApplicationsAsync(CancellationToken.None)).ShouldBe(before + 1);
    }

    [Fact]
    public async Task Sms_should_be_the_codes_of_the_day_and_how_many_of_them_were_entered()
    {
        await using var scope = postgres.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await SendAsync("2045-01-09 23:59", verified: "2045-01-10 00:01");
        await SendAsync("2045-01-10 00:00", verified: "2045-01-10 00:01");
        await SendAsync("2045-01-10 12:00", replaced: true);
        await SendAsync("2045-01-10 23:59", verified: "2045-01-11 00:01");
        await SendAsync("2045-01-11 00:00");

        var stats = await scope.ServiceProvider.GetRequiredService<IIdentityQueries>()
            .GetSmsStatsAsync(new DateOnly(2045, 1, 10), CancellationToken.None);

        stats.ShouldBe(new SmsStats(Sent: 3, Confirmed: 2));

        async Task SendAsync(string at, string? verified = null, bool replaced = false)
        {
            var code = OtpCode.Issue(Guid.NewGuid(), TestSecrets.NewPhone(), new byte[32], Baku(at), TimeSpan.FromMinutes(5), null);
            var entry = db.OtpCodes.Add(code);
            entry.Property(c => c.VerifiedAt).CurrentValue = verified is null ? null : Baku(verified);
            entry.Property(c => c.ClosedAt).CurrentValue = replaced ? Baku(at).AddMinutes(1) : entry.Entity.VerifiedAt;
            await db.SaveChangesAsync();
        }
    }

    // ---- helpers ----

    /// <param name="Days">Null: until it is shown.</param>
    private sealed record Hiding(int DaysAgo, int? Days, int? ShownDaysAgo = null);

    private static readonly ApplicationForm Form = new(
        "Test MMC", "1400000001", "Test Director", "Test Arena", "Test küç. 1", "Yasamal", 40.38, 49.80, [], "08:00", "24:00",
        [
            new FieldForm("№1", "5x5", "ArtificialGrass", true, 40, 20, 6000),
            new FieldForm("№2", "5x5", "ArtificialGrass", true, 40, 20, 6000),
        ]);

    private static DateTimeOffset Baku(string local) =>
        new DateTimeOffset(DateTime.Parse(local, System.Globalization.CultureInfo.InvariantCulture), TimeSpan.FromHours(4)).ToUniversalTime();

    private async Task<BookingStats> BookingsAsync(string now)
    {
        await using var scope = postgres.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IBookingsQueries>().GetStatsAsync(Baku(now), CancellationToken.None);
    }

    /// <param name="start">In Baku, for half an hour, on a field of its own.</param>
    /// <param name="status">A status of a match, or OwnerBlock.</param>
    private async Task BookAsync(string start, string status, string made = "2040-01-01 00:00", long price = 1000)
    {
        await using var command = postgres.DataSource.CreateCommand("""
            INSERT INTO bookings.bookings
                (id, field_id, owner_id, kind, held_by, period, status, cancel_reason, price_minor, hold_expires_at, created_at, updated_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(),
                CASE @status WHEN 'OwnerBlock' THEN 'OwnerBlock' ELSE 'Match' END,
                CASE @status WHEN 'OwnerBlock' THEN NULL ELSE gen_random_uuid() END,
                tstzrange(@start, @start + interval '30 minutes'),
                CASE @status WHEN 'OwnerBlock' THEN 'Confirmed' ELSE @status END,
                CASE @status WHEN 'Cancelled' THEN 'ByCaptain' END, @price,
                CASE @status WHEN 'OwnerBlock' THEN NULL ELSE @made END, @made, @made)
            """);
        command.Parameters.AddWithValue("status", status);
        command.Parameters.AddWithValue("start", Baku(start));
        command.Parameters.AddWithValue("made", Baku(made));
        command.Parameters.AddWithValue("price", price);
        await command.ExecuteNonQueryAsync();
    }
}
