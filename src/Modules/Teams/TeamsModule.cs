using Championships.Contracts;
using Common.Endpoints;
using Common.Messaging;
using FluentValidation;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Teams.Consumers;
using Teams.Contracts;
using Teams.Data;
using Teams.Domain;
using Teams.Facade;

namespace Teams;

/// <summary>Teams, rosters and the team rating log. Needs <c>AddFileStorage</c> and <c>AddPlayers</c>.</summary>
public static class TeamsModule
{
    internal const string Schema = "teams";

    public static IServiceCollection AddTeams(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
                               ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured.");

        services.AddDbContext<TeamsDbContext>(options => ConfigureDbContext(options, connectionString));

        services.AddOptions<TeamsOptions>()
            .Bind(configuration.GetSection(TeamsOptions.SectionName))
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<TeamsOptions>, TeamsOptionsValidator>());
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<ITeamsQueries, TeamsQueries>();
        services.AddScoped<GameResultConsumer>();

        services.AddModuleHandlers(typeof(TeamsModule).Assembly);
        services.AddValidatorsFromAssembly(typeof(TeamsModule).Assembly, includeInternalTypes: true);

        return services;
    }

    public static IEndpointRouteBuilder MapTeams(this IEndpointRouteBuilder app) =>
        app.MapModuleEndpoints(typeof(TeamsModule).Assembly);

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleGameResultChangedAsync(
        IServiceScopeFactory scopes, GameResultChangedV1 message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<GameResultConsumer>().HandleAsync(message, cancellationToken);
    }

    /// <summary>Applies pending migrations of this module. Called only from the separate --migrate step.</summary>
    public static async Task MigrateTeamsAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TeamsDbContext>();
        await db.Database.MigrateAsync(cancellationToken);
    }

    /// <summary>Part of the --seed step, Development only (checked in Api).</summary>
    public static async Task<IReadOnlyList<Guid>> SeedTeamsAsync(
        this IServiceProvider services, IReadOnlyList<Guid> playerIds, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        return await DevelopmentSeed.RunAsync(
            scope.ServiceProvider.GetRequiredService<TeamsDbContext>(),
            playerIds,
            scope.ServiceProvider.GetRequiredService<IOptions<TeamsOptions>>().Value,
            scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow(),
            cancellationToken);
    }

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__EFMigrationsHistory", Schema))
            .UseSnakeCaseNamingConvention();
}
