using Access;
using Api.Messaging;
using Bookings;
using Championships;
using Community;
using Companies;
using Fields;
using Identity;
using Matches;
using Microsoft.EntityFrameworkCore;
using Players;
using Settings;
using Teams;

namespace Api.Database;

internal static class DatabaseBootstrap
{
    public static IServiceCollection AddDatabaseBootstrap(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
                               ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured.");

        services.AddDbContext<BootstrapDbContext>(options => Configure(options, connectionString));
        return services;
    }

    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString);

    /// <summary>
    /// The --migrate step: extensions first, then every module in turn, then Wolverine's envelope tables.
    /// Never runs on application start.
    /// </summary>
    public static async Task MigrateAllAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        await using (var scope = services.CreateAsyncScope())
        {
            var bootstrap = scope.ServiceProvider.GetRequiredService<BootstrapDbContext>();
            await bootstrap.Database.MigrateAsync(cancellationToken);
        }

        await services.MigrateIdentityAsync(cancellationToken);
        await services.MigrateFieldsAsync(cancellationToken);
        await services.MigrateCompaniesAsync(cancellationToken);
        await services.MigratePlayersAsync(cancellationToken);
        await services.MigrateTeamsAsync(cancellationToken);
        await services.MigrateSettingsAsync(cancellationToken);
        await services.MigrateBookingsAsync(cancellationToken);
        await services.MigrateMatchesAsync(cancellationToken);
        await services.MigrateAccessAsync(cancellationToken);
        await services.MigrateChampionshipsAsync(cancellationToken);
        await services.MigrateCommunityAsync(cancellationToken);
        await services.MigrateMessagingAsync();
    }

    /// <summary>The --seed step: a test owner with approved complexes, applications to review, players, teams, matches, staff, championships and the forum.</summary>
    public static async Task SeedAllAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        var (ownerId, companyApplicantId, fieldApplicantIds, playerIds, squadPlayerIds) = await services.SeedIdentityAsync(cancellationToken);
        IReadOnlyList<Guid> everybody = [.. playerIds, .. squadPlayerIds];
        await services.SeedFieldsAsync(ownerId, fieldApplicantIds, cancellationToken);
        await services.SeedCompaniesAsync(companyApplicantId, cancellationToken);
        await services.SeedPlayersAsync(everybody, cancellationToken);
        var teamIds = await services.SeedTeamsAsync(everybody, cancellationToken);
        var bookings = await services.SeedBookingsAsync(ownerId, playerIds, squadPlayerIds, cancellationToken);
        var scanned = await services.SeedMatchesAsync(bookings, everybody, cancellationToken);
        await services.SeedAccessAsync(ownerId, playerIds, scanned, cancellationToken);
        await services.SeedResultsAsync(bookings, playerIds, cancellationToken);
        var hours = await services.SeedChampionshipsAsync(teamIds, playerIds, cancellationToken);
        await services.SeedGameHoursAsync(hours, cancellationToken);
        await services.SeedCommunityAsync(everybody, cancellationToken);
    }
}
