using Access;
using Api.Database;
using Api.Messaging;
using Bookings;
using Championships;
using Community;
using Companies;
using Fields;
using Identity;
using Matches;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Players;
using Settings;
using Teams;
using Testcontainers.PostgreSql;
using Wolverine;
using Wolverine.Persistence.Durability;

namespace IntegrationTests;

/// <summary>
/// One real PostgreSQL (PostGIS image) per test run, migrated through the same path as <c>--migrate</c>,
/// Wolverine's envelope tables included. The host is built but never started: migrations need no messaging.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgis/postgis:17-3.5")
        .WithDatabase("oyna")
        .WithUsername("oyna")
        .WithPassword("oyna_test")
        // A host uses two pools: EF Core's and Wolverine's own. The race tests raise the EF pool to 50; with
        // Wolverine's pool next to it the default max_connections (100) is not enough for one test.
        .WithCommand("-c", "max_connections=200")
        .Build();

    public NpgsqlDataSource DataSource { get; private set; } = null!;

    public string ConnectionString { get; private set; } = null!;

    private IHost _host = null!;

    internal IServiceProvider Services => _host.Services;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        var connectionString = _container.GetConnectionString() + ";Include Error Detail=true";
        ConnectionString = connectionString;
        DataSource = NpgsqlDataSource.Create(connectionString);

        _host = BuildModules(connectionString);
        await Services.MigrateAllAsync(CancellationToken.None);
    }

    /// <summary>A database next to the shared one, for a test that needs another day or an empty start. Migrated.</summary>
    internal async Task<string> CreateDatabaseAsync()
    {
        var name = $"test_{Guid.NewGuid():N}";
        await using (var create = DataSource.CreateCommand($"CREATE DATABASE {name}"))
        {
            await create.ExecuteNonQueryAsync();
        }

        var connectionString = new NpgsqlConnectionStringBuilder(ConnectionString) { Database = name }.ConnectionString;
        using var host = BuildModules(connectionString);
        await host.Services.MigrateAllAsync(CancellationToken.None);
        return connectionString;
    }

    private static IHost BuildModules(string connectionString)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(
            new Dictionary<string, string?>(TestSecrets.Settings) { ["ConnectionStrings:Database"] = connectionString });
        builder.Services
            .AddDatabaseBootstrap(builder.Configuration)
            .AddIdentity(builder.Configuration)
            .AddFields(builder.Configuration)
            .AddCompanies(builder.Configuration)
            .AddPlayers(builder.Configuration)
            .AddTeams(builder.Configuration)
            .AddSettings(builder.Configuration)
            .AddBookings(builder.Configuration)
            .AddMatches(builder.Configuration)
            .AddAccess(builder.Configuration)
            .AddChampionships(builder.Configuration)
            .AddCommunity(builder.Configuration);
        builder.UseWolverine(options => Messaging.Configure(options, connectionString));
        return builder.Build();
    }

    /// <summary>
    /// Empties Wolverine's envelope tables before a test host starts, so it does not run the timers and events that
    /// earlier tests left behind. Each test checks only the envelopes it wrote itself.
    /// </summary>
    internal void ResetMessaging() =>
        Services.GetRequiredService<IMessageStore>().Admin.ClearAllAsync().GetAwaiter().GetResult();

    public async Task DisposeAsync()
    {
        _host.Dispose();
        await DataSource.DisposeAsync();
        await _container.DisposeAsync();
    }
}

/// <summary>
/// Npgsql keeps one global pool per connection string, and idle connections live in it for minutes after the host
/// that opened them has stopped. Every host of this collection releases them when it stops, so one test class does
/// not use up max_connections for the next. Safe because the collection runs its tests one at a time.
/// </summary>
internal static class TestPools
{
    public static void Release() => NpgsqlConnection.ClearAllPools();
}

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "postgres";
}
