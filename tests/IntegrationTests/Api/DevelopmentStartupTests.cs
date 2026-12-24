using Api.Database;
using IntegrationTests.Fields;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Hosting;
using Shouldly;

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
        (reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2)).ShouldBe((3, 6, 1));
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
