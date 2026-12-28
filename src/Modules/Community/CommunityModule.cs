using Common.Endpoints;
using Common.Messaging;
using Community.Contracts;
using Community.Data;
using Community.Facade;
using Community.Features;
using FluentValidation;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Community;

/// <summary>The forum with its complaints. Needs <c>AddPlayers</c>, <c>AddFields</c> and <c>AddAccess</c>.</summary>
public static class CommunityModule
{
    internal const string Schema = "community";

    public static IServiceCollection AddCommunity(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
                               ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured.");

        services.AddDbContext<CommunityDbContext>(options => ConfigureDbContext(options, connectionString));
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ICommunityQueries, CommunityQueries>();
        services.AddScoped<ForumStore>();
        services.AddScoped<ForumViews>();

        services.AddModuleHandlers(typeof(CommunityModule).Assembly);
        services.AddValidatorsFromAssembly(typeof(CommunityModule).Assembly, includeInternalTypes: true);

        return services;
    }

    public static IEndpointRouteBuilder MapCommunity(this IEndpointRouteBuilder app) =>
        app.MapModuleEndpoints(typeof(CommunityModule).Assembly);

    /// <summary>Applies pending migrations of this module. Called only from the separate --migrate step.</summary>
    public static async Task MigrateCommunityAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<CommunityDbContext>().Database.MigrateAsync(cancellationToken);
    }

    /// <summary>Part of the --seed step, Development only (checked in Api).</summary>
    public static async Task SeedCommunityAsync(
        this IServiceProvider services, IReadOnlyList<Guid> playerIds, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        await DevelopmentSeed.RunAsync(
            scope.ServiceProvider.GetRequiredService<CommunityDbContext>(),
            playerIds,
            scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow(),
            cancellationToken);
    }

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__EFMigrationsHistory", Schema))
            .UseSnakeCaseNamingConvention();
}
