using System.Globalization;
using System.Text.Json;
using Access;
using Access.Data;
using Api.Database;
using Bookings.Contracts;
using Bookings.Features.Owner;
using Common.Messaging;
using Common.Text;
using IntegrationTests.Fields;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Shouldly;
using Wolverine;

namespace IntegrationTests.Api;

/// <summary>
/// The real Program in Development, with nothing replaced: the container is validated on build there, so a service
/// no module registers (IFieldsQueries before Fields existed) fails the start and the --migrate step.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class DevelopmentStartupTests(PostgresFixture postgres, FilesFixture files) : IClassFixture<FilesFixture>
{
    [Fact]
    public async Task Program_should_build_in_Development_and_run_the_migrate_step_twice()
    {
        await using var factory = new DevelopmentFactory(postgres);

        var services = factory.Services;   // builds the host: ValidateOnBuild runs here

        await services.MigrateAllAsync(CancellationToken.None);
        await services.MigrateAllAsync(CancellationToken.None);
        services.ShouldNotBeNull();
    }

    [Fact]
    public async Task The_seed_step_should_add_bookable_fields_once()
    {
        await using var factory = new DevelopmentFactory(postgres, files.Settings);

        await factory.Services.SeedAllAsync(CancellationToken.None);
        await factory.Services.SeedAllAsync(CancellationToken.None);

        await using var command = postgres.DataSource.CreateCommand("""
            SELECT count(DISTINCT c.id), count(f.id), count(DISTINCT c.owner_id)
            FROM fields.complexes c JOIN fields.fields f ON f.complex_id = c.id
            WHERE c.id::text LIKE '5eed0000%'
              AND EXISTS (SELECT 1 FROM identity.user_roles r WHERE r.user_id = c.owner_id AND r.role = 'Owner')
            """);
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        (reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2)).ShouldBe((3, 7, 1));
    }

    [Fact]
    public async Task The_seed_step_should_add_players_with_logs_and_friends_once()
    {
        await using var factory = new DevelopmentFactory(postgres, files.Settings);

        await factory.Services.SeedAllAsync(CancellationToken.None);
        await using (var remove = postgres.DataSource.CreateCommand("""
            DELETE FROM players.friendships f USING identity.users a, identity.users b
            WHERE a.phone = '+994500000301' AND b.phone = '+994500000302'
              AND f.low_id = least(a.id, b.id) AND f.high_id = greatest(a.id, b.id)
            """))
        {
            (await remove.ExecuteNonQueryAsync()).ShouldBe(1);
        }

        await factory.Services.SeedAllAsync(CancellationToken.None);

        await using var command = postgres.DataSource.CreateCommand("""
            WITH p AS (SELECT p.* FROM players.players p JOIN identity.users u ON u.id = p.id WHERE u.phone LIKE '+9945000003__')
            SELECT count(*), count(*) FILTER (WHERE rated_matches >= 10),
                   count(*) FILTER (WHERE rating = (SELECT rating_after FROM players.rating_changes c WHERE c.player_id = p.id ORDER BY id DESC LIMIT 1)
                       AND rated_matches = (SELECT count(*) FROM players.rating_changes c WHERE c.player_id = p.id AND kind = 'Match')
                       AND rating = (SELECT sum(delta) + min(rating_after) FILTER (WHERE kind = 'Start') FROM players.rating_changes c WHERE c.player_id = p.id)),
                   (SELECT count(*) FROM players.friendships f WHERE f.low_id IN (SELECT id FROM p))
            FROM p
            """);
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        (reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2), reader.GetInt64(3)).ShouldBe((20, 16, 20, 16));
    }

    [Fact]
    public async Task The_seed_step_should_add_matches_in_every_state_once_and_new_ones_when_they_are_over()
    {
        const string states = """
            SELECT string_agg(line, ' ' ORDER BY line COLLATE "C") FROM (
                SELECT m.access || m.capacity || m.status || '/' || b.status || ':'
                    || (SELECT count(*) FROM matches.seats s WHERE s.match_id = m.id) || '+'
                    || (SELECT count(*) FROM matches.open_joins j WHERE j.match_id = m.id)
                    || CASE WHEN m.split_at IS NULL THEN '' ELSE 'split' END
                    || coalesce('=' || r.status || coalesce('/' || r.source, ''), '')
                    || coalesce((SELECT string_agg('!' || d.kind, '') FROM matches.disputes d WHERE d.match_id = m.id), '') AS line
                FROM matches.matches m JOIN bookings.bookings b ON b.id = m.booking_id LEFT JOIN matches.results r ON r.match_id = m.id
                WHERE b.id::text LIKE '5eed0000-0000-4000-c000-%' AND b.id::text NOT LIKE '5eed0000-0000-4000-c000-02%') l
            """;
        const string timers = """
            SELECT count(*) FROM wolverine.wolverine_incoming_envelopes e
            WHERE e.status = 'Scheduled' AND EXISTS (
                SELECT 1 FROM matches.matches m
                WHERE m.status = 'Active' AND m.booking_id::text LIKE '5eed0000-0000-4000-c000-%'
                  AND (position(convert_to(m.id::text, 'UTF8') in e.body) > 0 OR position(convert_to(m.booking_id::text, 'UTF8') in e.body) > 0))
            """;
        const string coming =
            "Closed14Active/Confirmed:3+2 Open10Active/Confirmed:10+0split Open22Active/Confirmed:4+0 OpenByRequest10Active/Confirmed:3+3";
        const string open = "Open10Active/Confirmed:10+0split";
        const string tomorrow = "Closed10Active/Confirmed:6+0 Closed14Active/Confirmed:14+0";
        const string played = "Open10Finished/Completed:10+0split=";
        const string past = $"Open10Cancelled/Cancelled:6+0 {played}Final/NoResult {played}Final/Agreed "
            + $"{played}AwaitingScores {played}OneSubmitted {played}Accepted/Agreed {played}Disputed!Score {played}Accepted/Agreed!Person";
        await using var factory = new DevelopmentFactory(postgres, files.Settings);
        _ = factory.Services;   // starting a host clears the stored messages, also those of a seed from another test
        foreach (var table in new[] { "check_ins", "tickets", "no_shows" })
        {
            await ScalarAsync($"""
                DELETE FROM access.{table} WHERE match_id IN (
                    SELECT id FROM matches.matches WHERE booking_id::text LIKE '5eed0000-0000-4000-c000-%')
                """);
        }

        await ScalarAsync("""
            DELETE FROM matches.dispute_answers WHERE dispute_id IN (
                SELECT d.id FROM matches.disputes d JOIN matches.matches m ON m.id = d.match_id
                WHERE m.booking_id::text LIKE '5eed0000-0000-4000-c000-%')
            """);
        foreach (var table in new[] { "open_joins", "score_reports", "disputes", "results", "seats", "matches" })
        {
            await ScalarAsync($"""
                DELETE FROM matches.{table} WHERE {(table == "matches" ? "id" : "match_id")} IN (
                    SELECT id FROM matches.matches WHERE booking_id::text LIKE '5eed0000-0000-4000-c000-%')
                """);
        }

        await ScalarAsync("DELETE FROM bookings.bookings WHERE id::text LIKE '5eed0000-0000-4000-c000-%'");

        await factory.Services.SeedAllAsync(CancellationToken.None);
        await factory.Services.SeedAllAsync(CancellationToken.None);

        (await ScalarAsync(states)).ShouldBe(Sorted($"{coming} {tomorrow} {open} {past}"));
        (await ScalarAsync(timers)).ShouldBeOneOf(13L, 14L);   // the gathering of the open match is over and may have run

        // The final one: eight played, one left late and one did not come.
        const string lines = """
            SELECT coalesce(string_agg(kind || n, ' ' ORDER BY kind), '') FROM (
                SELECT c.kind, count(*) AS n FROM players.rating_changes c JOIN matches.matches m ON m.id = c.match_id
                WHERE m.booking_id::text LIKE '5eed0000-0000-4000-c000-0102%' GROUP BY c.kind) k
            """;
        for (var i = 0; i < 400 && (string)(await ScalarAsync(lines))! == string.Empty; i++)
        {
            await Task.Delay(25);
        }

        (await ScalarAsync(lines)).ShouldBe("LateLeave1 Match8 NoShow1");

        // Eleven days later: all of them are over.
        await ScalarAsync("""
            WITH b AS (
                UPDATE bookings.bookings SET period = tstzrange(lower(period) - interval '11 days', upper(period) - interval '11 days'),
                    created_at = created_at - interval '11 days', hold_expires_at = hold_expires_at - interval '11 days',
                    id = overlay(id::text placing '20200101' from 29 for 8)::uuid
                WHERE id::text LIKE '5eed0000-0000-4000-c000-000%' RETURNING id)
            SELECT count(*) FROM b
            """);
        await ScalarAsync("""
            WITH m AS (
                UPDATE matches.matches SET starts_at = starts_at - interval '11 days', ends_at = ends_at - interval '11 days',
                    gather_deadline = gather_deadline - interval '11 days',
                    booking_id = overlay(booking_id::text placing '20200101' from 29 for 8)::uuid
                WHERE booking_id::text LIKE '5eed0000-0000-4000-c000-000%' RETURNING id)
            SELECT count(*) FROM m
            """);
        await factory.Services.SeedAllAsync(CancellationToken.None);

        (await ScalarAsync(states)).ShouldBe(Sorted($"{coming} {coming} {tomorrow} {open} {past}"));

        static string Sorted(string lines) => string.Join(' ', lines.Split(' ').Order(StringComparer.Ordinal));

        async Task<object?> ScalarAsync(string sql)
        {
            await using var command = postgres.DataSource.CreateCommand(sql);
            return await command.ExecuteScalarAsync();
        }
    }

    /// <summary>Ordinary bookings: enough for the chart of A-02, without matches, the same after a second run.</summary>
    [Fact]
    public async Task The_seed_step_should_fill_every_day_since_the_last_month_once()
    {
        const string rows = """
            SELECT count(*) || ' ' || coalesce(md5(string_agg(id::text, ',' ORDER BY id)), '')
            FROM bookings.bookings WHERE id::text LIKE '5eed0000-0000-4000-c001-%'
            """;
        const string wrong = """
            SELECT count(*) FROM bookings.bookings b
            WHERE b.id::text LIKE '5eed0000-0000-4000-c001-%'
              AND (b.created_at > now() OR b.created_at >= lower(b.period) OR EXISTS (SELECT 1 FROM matches.matches m WHERE m.booking_id = b.id)
                   OR b.status NOT IN ('Confirmed', 'Completed') OR (b.status = 'Confirmed') <> (upper(b.period) > now()))
            """;
        const string timers = """
            SELECT count(*) FROM bookings.bookings b
            WHERE b.id::text LIKE '5eed0000-0000-4000-c001-%' AND b.status = 'Confirmed' AND NOT EXISTS (
                SELECT 1 FROM wolverine.wolverine_incoming_envelopes e WHERE position(convert_to(b.id::text, 'UTF8') in e.body) > 0)
            """;
        await using var factory = new DevelopmentFactory(postgres, files.Settings);
        _ = factory.Services;
        await ScalarAsync("DELETE FROM bookings.bookings WHERE id::text LIKE '5eed0000-0000-4000-c001-%'");

        await factory.Services.SeedAllAsync(CancellationToken.None);
        var once = await ScalarAsync(rows);
        (await ScalarAsync(wrong)).ShouldBe(0L);
        (await ScalarAsync(timers)).ShouldBe(0L);
        await factory.Services.SeedAllAsync(CancellationToken.None);

        (await ScalarAsync(rows)).ShouldBe(once);
        await using var scope = factory.Services.CreateAsyncScope();
        var stats = await scope.ServiceProvider.GetRequiredService<IBookingsQueries>().GetStatsAsync(DateTimeOffset.UtcNow, CancellationToken.None);
        stats.Days.SkipLast(1).ShouldAllBe(d => d.Count >= 10);
        stats.TurnoverBefore.ShouldBeGreaterThan(0);

        async Task<object?> ScalarAsync(string sql)
        {
            await using var command = postgres.DataSource.CreateCommand(sql);
            return await command.ExecuteScalarAsync();
        }
    }

    /// <summary>Demos of several evenings: their checks are all overdue when the next seed starts the host.</summary>
    [Fact]
    public async Task A_seeded_match_that_is_over_should_give_nobody_a_no_show()
    {
        await using var factory = new DevelopmentFactory(postgres, files.Settings);
        await factory.Services.SeedAllAsync(CancellationToken.None);
        await using var scope = factory.Services.CreateAsyncScope();
        var booking = await ScalarAsync<Guid>("""
            SELECT booking_id FROM matches.matches WHERE booking_id::text LIKE '5eed0000-0000-4000-c000-0050%' ORDER BY starts_at DESC LIMIT 1
            """);

        await DevelopmentSeed.SettleAsync(
            scope.ServiceProvider.GetRequiredService<AccessDbContext>(), DateTimeOffset.UtcNow.AddHours(3), CancellationToken.None);
        await scope.ServiceProvider.GetRequiredService<IMessageBus>().InvokeAsync(new AccessModule.NoShowCheck(booking));

        var noShows = $"access.no_shows n JOIN matches.matches m ON m.id = n.match_id WHERE m.booking_id = '{booking}'";
        (await ScalarAsync<long>($"SELECT count(*) FROM {noShows}")).ShouldBe(7, "three of ten are in");
        (await ScalarAsync<long>($"SELECT count(*) FROM {noShows} AND n.voided_at IS NULL")).ShouldBe(0);

        async Task<T> ScalarAsync<T>(string sql)
        {
            await using var command = postgres.DataSource.CreateCommand(sql);
            return (T)(await command.ExecuteScalarAsync())!;
        }
    }

    /// <summary>What the screens of the owner and A-03 show after a seed, and that another one on the same day changes nothing.</summary>
    [Fact]
    public async Task The_seed_step_should_fill_the_settings_and_the_analytics_of_the_owner_once()
    {
        const string changes = """
            SELECT string_agg(concat_ws('|', c.name, x.status, x.old ->> 'name' <> x.new ->> 'name', x.old ->> 'address' <> x.new ->> 'address'), ' ' ORDER BY x.number)
            FROM fields.complex_changes x JOIN fields.complexes c ON c.id = x.complex_id WHERE c.id::text LIKE '5eed0000%'
            """;
        const string switchedOff = """
            SELECT count(*) FROM bookings.bookings b JOIN fields.fields f ON f.id = b.field_id
            WHERE f.id = '5eed0000-0000-4000-8000-000000000203' AND NOT f.is_active AND b.kind = 'Own' AND lower(b.period) > now()
            """;
        const string everything = """
            SELECT concat_ws(' ', (SELECT count(*) FROM bookings.bookings WHERE id::text LIKE '5eed0000%'), (SELECT count(*) FROM matches.matches),
                (SELECT count(*) FROM access.check_ins), (SELECT count(*) FROM access.no_shows), (SELECT count(*) FROM fields.complex_changes),
                (SELECT count(*) FROM fields.photo_uploads), (SELECT count(*) FROM fields.complex_photos), (SELECT count(*) FROM fields.owner_actions),
                (SELECT string_agg(created_at::text, ',' ORDER BY id) FROM fields.fields WHERE id::text LIKE '5eed0000%'))
            """;
        await using var factory = new DevelopmentFactory(postgres, files.Settings);
        await factory.Services.SeedAllAsync(CancellationToken.None);
        var once = await ScalarAsync<string>(everything);
        await factory.Services.SeedAllAsync(CancellationToken.None);

        (await ScalarAsync<string>(everything)).ShouldBe(once);
        (await ScalarAsync<string>(changes)).ShouldBe("Nəsimi Park|Waiting|f|t Xətai Sport|Waiting|t|f");
        (await ScalarAsync<long>(switchedOff)).ShouldBe(1);

        // Entries and no-shows of the old matches change no rating and leave no timer.
        const string old = "matches.matches m WHERE m.booking_id::text LIKE '5eed0000-0000-4000-c000-02%'";
        (await ScalarAsync<long>($"SELECT count(*) FROM {old}")).ShouldBe(28);
        (await ScalarAsync<long>($"SELECT count(*) FROM access.no_shows n WHERE n.match_id IN (SELECT m.id FROM {old})")).ShouldBe(8);
        (await ScalarAsync<long>($"SELECT count(*) FROM players.rating_changes r WHERE r.match_id IN (SELECT m.id FROM {old})")).ShouldBe(0);

        await using var scope = factory.Services.CreateAsyncScope();
        var ownerId = await ScalarAsync<Guid>("SELECT id FROM identity.users WHERE phone = '+994500000100'");
        foreach (var days in new[] { 7, 30, 90 })
        {
            var numbers = (await scope.ServiceProvider.GetRequiredService<IQueryHandler<GetAnalytics.Query, GetAnalytics.Response>>()
                .Handle(new GetAnalytics.Query(ownerId, days, ComplexId: null), CancellationToken.None)).Value;
            numbers.OccupancyPercent.Value!.Value.ShouldBeInRange(20, 80, $"{days} days");
            numbers.OccupancyPercent.Before!.Value.ShouldBeInRange(20, 80, $"{days} days");
            numbers.ExpectedIncomeMinor.Before.ShouldBeGreaterThan(0);
            numbers.NoShows.Players.ShouldBeGreaterThan(0);
            numbers.Weeks.ShouldAllBe(w => w.IncomeMinor > 0);
        }

        // Somebody decides in a demo: the next one has both again.
        await ScalarAsync<object>($"""
            UPDATE fields.complex_changes SET status = 'Rejected', closed_at = now(), decided_by = '{ownerId}', reason = 'Test'
            WHERE complex_id = '5eed0000-0000-4000-8000-000000000002' RETURNING id
            """);
        await factory.Services.SeedAllAsync(CancellationToken.None);
        (await ScalarAsync<string>(changes)).ShouldBe("Nəsimi Park|Rejected|f|t Xətai Sport|Waiting|t|f Nəsimi Park|Waiting|f|t");

        async Task<T> ScalarAsync<T>(string sql)
        {
            await using var command = postgres.DataSource.CreateCommand(sql);
            return (T)(await command.ExecuteScalarAsync())!;
        }
    }

    [Fact]
    public async Task The_seed_step_should_show_the_owner_every_state_tomorrow()
    {
        await using var factory = new DevelopmentFactory(postgres, files.Settings);
        await factory.Services.SeedAllAsync(CancellationToken.None);
        await factory.Services.SeedAllAsync(CancellationToken.None);
        await using var scope = factory.Services.CreateAsyncScope();
        await using var command = postgres.DataSource.CreateCommand("SELECT id FROM identity.users WHERE phone = '+994500000100'");
        var owner = new Caller((Guid)(await command.ExecuteScalarAsync())!, IsOwner: true);
        var tomorrow = BakuTime.DateOf(DateTimeOffset.UtcNow).AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var calendar = (await scope.ServiceProvider.GetRequiredService<IQueryHandler<GetCalendar.Query, GetCalendar.Response>>()
            .Handle(new GetCalendar.Query(owner, Guid.Parse("5eed0000-0000-4000-8000-000000000001"), tomorrow, "Day"), CancellationToken.None)).Value;

        var entries = calendar.Fields.SelectMany(f => f.Days.Single().Entries).ToList();
        entries.Select(e => e.State).Distinct().Order().ShouldBe(["Closed", "Confirmed", "Game", "Gathering", "Held", "Own"]);
        entries.Where(e => e.State == "Held").ShouldHaveSingleItem();
        entries.Single(e => e.State == "Own").Own!.IsRepeated.ShouldBeTrue();
        entries.Single(e => e.State == "Closed").Closing!.Reason.ShouldBe("Repair");
    }

    /// <summary>A booking is shown live in the evening: asked the way a player asks, for every day that the seed fills.</summary>
    [Fact]
    public async Task The_seed_step_should_leave_the_evening_free_on_fields_of_two_complexes()
    {
        await using var factory = new DevelopmentFactory(postgres, files.Settings);
        await factory.Services.SeedAllAsync(CancellationToken.None);
        await factory.Services.SeedAllAsync(CancellationToken.None);
        var client = factory.CreateClient();
        var today = BakuTime.DateOf(DateTimeOffset.UtcNow);
        var fields = new List<(Guid Id, Guid ComplexId)>();
        await using (var command = postgres.DataSource.CreateCommand(
            "SELECT id, complex_id FROM fields.fields WHERE id::text LIKE '5eed0000-0000-4000-8000-%' AND is_active"))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                fields.Add((reader.GetGuid(0), reader.GetGuid(1)));
            }
        }

        for (var day = 1; day <= 7; day++)
        {
            var free = new HashSet<Guid>();
            var taken = 0;
            foreach (var (id, complexId) in fields)
            {
                using var hours = JsonDocument.Parse(
                    await client.GetStringAsync($"/api/v1/fields/{id}/hours?date={today.AddDays(day):yyyy-MM-dd}"));
                var evening = hours.RootElement.GetProperty("hours").EnumerateArray()
                    .Where(h => string.CompareOrdinal(h.GetProperty("time").GetString(), "18:00") >= 0
                        && string.CompareOrdinal(h.GetProperty("time").GetString(), "22:00") <= 0)
                    .Select(h => h.GetProperty("status").GetString()).ToList();
                evening.Count.ShouldBe(9);   // every half hour from 18:00 to 22:00, one hour each
                taken += evening.Count(s => s == "Taken");
                if (evening.All(s => s == "Free"))
                {
                    free.Add(complexId);
                }
            }

            free.Count.ShouldBeGreaterThanOrEqualTo(2, $"{today.AddDays(day)}");
            if (day <= 2)
            {
                taken.ShouldBeGreaterThan(0);   // the other fields are not empty
            }
        }
    }

    [Fact]
    public async Task The_seed_step_should_add_staff_photos_and_a_match_that_can_be_scanned_now()
    {
        const string read = """
            WITH open AS (
                SELECT m.* FROM matches.matches m
                WHERE m.booking_id::text LIKE '5eed0000-0000-4000-c000-0050%' AND m.entry_opens_at <= now() AND m.ends_at > now())
            SELECT concat_ws(' ',
                (SELECT string_agg(role, ',' ORDER BY role, complex_id) FROM access.staff WHERE phone LIKE '+99450000040_' AND removed_at IS NULL),
                (SELECT count(*) FROM players.players p JOIN identity.users u ON u.id = p.id WHERE u.phone LIKE '+9945000003__' AND p.photo_key IS NOT NULL),
                (SELECT count(*) FROM open),
                (SELECT string_agg(status || n, ',' ORDER BY status) FROM (
                    SELECT status, count(*) AS n FROM access.tickets WHERE match_id IN (SELECT id FROM open) GROUP BY status) t),
                (SELECT count(*) FROM access.check_ins WHERE match_id IN (SELECT id FROM open) AND status = 'Confirmed'),
                (SELECT count(*) FROM matches.seats s JOIN matches.matches m ON m.id = s.match_id
                 WHERE m.booking_id::text LIKE '5eed0000-0000-4000-c000-%' AND m.ends_at > now() AND s.status = 'Taken'
                   AND NOT EXISTS (SELECT 1 FROM access.tickets t WHERE t.seat_id = s.id)))
            """;
        await using var factory = new DevelopmentFactory(postgres, files.Settings);

        await factory.Services.SeedAllAsync(CancellationToken.None);
        await factory.Services.SeedAllAsync(CancellationToken.None);

        await using var command = postgres.DataSource.CreateCommand(read);
        (await command.ExecuteScalarAsync()).ShouldBe("Manager,Scanner,Scanner,Scanner 19 1 Issued9,Pending1 3 0");
    }

    /// <summary>Every status, the two of the demo (requests to decide, one approval away from full) and a team that can apply.</summary>
    [Fact]
    public async Task The_seed_step_should_add_a_championship_in_every_status_once_and_a_new_one_when_the_registration_is_over()
    {
        const string states = """
            SELECT string_agg(line, ' ' ORDER BY line COLLATE "C") FROM (
                SELECT substr(c.id::text, 25, 4)::int || c.status || c.places || ':' || coalesce((
                    SELECT string_agg(status || n, ',' ORDER BY status COLLATE "C") FROM (
                        SELECT status, count(*) AS n FROM championships.applications a WHERE a.championship_id = c.id GROUP BY status) s), '')
                    || CASE WHEN c.groups_formed_at IS NULL THEN '' ELSE '=' || (
                        SELECT count(DISTINCT group_no) FROM championships.applications a WHERE a.championship_id = c.id) END AS line
                FROM championships.championships c WHERE c.id::text LIKE '5eed0000-0000-4000-d000-%') l
            """;
        const string timers = """
            SELECT string_agg(substr(c.id::text, 25, 4)::int::text, ' ' ORDER BY c.id) FROM championships.championships c
            WHERE c.id::text LIKE '5eed0000-0000-4000-d000-%' AND EXISTS (
                SELECT 1 FROM wolverine.wolverine_incoming_envelopes e
                WHERE e.status = 'Scheduled' AND position(convert_to(c.id::text, 'UTF8') in e.body) > 0
                  AND e.execution_time = (c.registration_until + 1)::timestamp AT TIME ZONE 'Asia/Baku' + interval '60 seconds')
            """;
        const string others = "2Registration8:Approved7,Waiting1 3Closed8:Approved8 4Running8:Approved8=2 5Finished6:Approved6=1 "
            + "6Cancelled8:Approved2 7Draft8:";
        const string open = "1Registration16:Approved4,Rejected1,Waiting3";
        await using var factory = new DevelopmentFactory(postgres, files.Settings);
        _ = factory.Services;
        await ScalarAsync("""
            DELETE FROM championships.goals; DELETE FROM championships.team_times; DELETE FROM championships.games;
            DELETE FROM bookings.game_slots; DELETE FROM bookings.bookings WHERE kind = 'Championship'
            """);
        foreach (var table in new[] { "squad_players", "applications", "championships" })
        {
            await ScalarAsync($"""
                DELETE FROM championships.{table} WHERE {(table == "championships" ? "id" : "championship_id")}::text LIKE '5eed0000-0000-4000-d000-%'
                """);
        }

        await factory.Services.SeedAllAsync(CancellationToken.None);
        (await ScalarAsync(states)).ShouldBe($"{open} {others}");
        (await ScalarAsync(timers)).ShouldBe("1 2");
        await factory.Services.SeedAllAsync(CancellationToken.None);
        (await ScalarAsync(states)).ShouldBe($"{open} {others}");

        // One player of Yasamal FC is in the squad of Baku Lions.
        (await ScalarAsync("""
            SELECT string_agg(u.phone, ' ') FROM championships.squad_players s
            JOIN championships.applications a ON a.id = s.application_id JOIN identity.users u ON u.id = s.player_id
            JOIN teams.members m ON m.player_id = s.player_id
            JOIN teams.members captain ON captain.team_id = m.team_id AND captain.role = 'Captain'
            JOIN identity.users c ON c.id = captain.player_id
            WHERE a.championship_id::text LIKE '5eed0000-0000-4000-d000-0001%' AND a.status = 'Waiting' AND c.phone = '+994500000300'
            """)).ShouldBe("+994500000309");

        await ScalarAsync("""
            UPDATE championships.championships SET registration_until = registration_until - 30
            WHERE id::text LIKE '5eed0000-0000-4000-d000-0001%'
            """);
        await factory.Services.SeedAllAsync(CancellationToken.None);
        (await ScalarAsync(states)).ShouldBe($"{open} {open} {others}");

        async Task<object?> ScalarAsync(string sql)
        {
            await using var command = postgres.DataSource.CreateCommand(sql);
            return await command.ExecuteScalarAsync();
        }
    }

    [Fact]
    public async Task The_seed_step_should_add_two_field_applications_that_can_be_decided()
    {
        const string read = """
            SELECT string_agg(a.status || ' ' || (SELECT string_agg(kind, ',' ORDER BY kind) FROM fields.application_files f WHERE f.application_id = a.id),
                ' | ' ORDER BY u.phone)
            FROM fields.applications a JOIN identity.users u ON u.id = a.applicant_id WHERE u.phone IN ('+994500000201', '+994500000202')
            """;
        await using var factory = new DevelopmentFactory(postgres, files.Settings);

        await factory.Services.SeedAllAsync(CancellationToken.None);
        await factory.Services.SeedAllAsync(CancellationToken.None);

        await using (var seeded = postgres.DataSource.CreateCommand(read))
        {
            (await seeded.ExecuteScalarAsync()).ShouldBe(
                "Submitted DirectorId,Lease,Photo,Registration | Submitted DirectorId,Lease,Photo,Registration");
        }

        (await files.KeysAsync("applications/5eed0000")).Length.ShouldBe(8);
        await using (var decide = postgres.DataSource.CreateCommand("""
            UPDATE fields.applications SET status = 'Rejected', decided_at = now(), decided_by = applicant_id, reject_reason = 'Other', reject_message = 'Test'
            WHERE id = '5eed0000-0000-4000-8000-000000002001'
            """))
        {
            (await decide.ExecuteNonQueryAsync()).ShouldBe(1);
        }

        await factory.Services.SeedAllAsync(CancellationToken.None);
        await using var again = postgres.DataSource.CreateCommand(read);
        ((string)(await again.ExecuteScalarAsync())!).ShouldStartWith("Rejected ");
        (await files.KeysAsync("applications/5eed0000")).Length.ShouldBe(8);
    }

    [Fact]
    public async Task The_seed_step_should_add_one_company_application_and_leave_a_decided_one_alone()
    {
        await using var factory = new DevelopmentFactory(postgres, files.Settings);

        await factory.Services.SeedAllAsync(CancellationToken.None);

        const string read = """
            SELECT a.status || '|' || f.storage_key
            FROM companies.applications a
            JOIN companies.application_files f ON f.application_id = a.id
            JOIN identity.users u ON u.id = a.applicant_id
            WHERE u.phone = '+994500000200'
            """;
        var key = (await files.KeysAsync("company-applications/5eed0000")).ShouldHaveSingleItem();
        await using (var seeded = postgres.DataSource.CreateCommand(read))
        {
            (await seeded.ExecuteScalarAsync()).ShouldBe($"Submitted|{key}");
        }

        await using (var decide = postgres.DataSource.CreateCommand("""
            UPDATE companies.applications
            SET status = 'Rejected', decided_at = now(), decided_by = applicant_id, reject_reason = 'Other', reject_message = 'Test'
            WHERE id::text LIKE '5eed0000%'
            """))
        {
            (await decide.ExecuteNonQueryAsync()).ShouldBe(1);
        }

        await factory.Services.SeedAllAsync(CancellationToken.None);

        await using var again = postgres.DataSource.CreateCommand(read);
        (await again.ExecuteScalarAsync()).ShouldBe($"Rejected|{key}");
    }
}

/// <summary>The real Program in Development with nothing replaced, over the test database.</summary>
internal sealed class DevelopmentFactory(PostgresFixture postgres, Dictionary<string, string?>? settings = null) : WebApplicationFactory<Program>
{
    protected override IHost CreateHost(IHostBuilder builder)
    {
        postgres.ResetMessaging();
        return base.CreateHost(builder);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Development);
        builder.UseSetting("ConnectionStrings:Database", postgres.ConnectionString);
        foreach (var (key, value) in TestSecrets.Settings.Concat(settings ?? []))
        {
            builder.UseSetting(key, value);
        }
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        TestPools.Release();
    }
}
