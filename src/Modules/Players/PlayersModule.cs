using Common.Endpoints;
using Common.Files;
using Common.Messaging;
using FluentValidation;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Matches.Contracts;
using Players.Consumers;
using Players.Contracts;
using Players.Data;
using Players.Domain;
using Players.Facade;

namespace Players;

/// <summary>Profiles, the rating log and friends. Needs <c>AddFileStorage</c>.</summary>
public static class PlayersModule
{
    internal const string Schema = "players";

    public static IServiceCollection AddPlayers(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
                               ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured.");

        services.AddDbContext<PlayersDbContext>(options => ConfigureDbContext(options, connectionString));

        services.AddOptions<PlayersOptions>()
            .Bind(configuration.GetSection(PlayersOptions.SectionName))
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<PlayersOptions>, PlayersOptionsValidator>());
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IPlayersQueries, PlayersQueries>();
        services.AddScoped<MatchResultConsumer>();

        services.AddModuleHandlers(typeof(PlayersModule).Assembly);
        services.AddValidatorsFromAssembly(typeof(PlayersModule).Assembly, includeInternalTypes: true);

        return services;
    }

    public static IEndpointRouteBuilder MapPlayers(this IEndpointRouteBuilder app) =>
        app.MapModuleEndpoints(typeof(PlayersModule).Assembly);

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleMatchResultFinalizedAsync(
        IServiceScopeFactory scopes, MatchResultFinalizedV1 message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<MatchResultConsumer>().HandleAsync(message, cancellationToken);
    }

    /// <summary>Applies pending migrations of this module. Called only from the separate --migrate step.</summary>
    public static async Task MigratePlayersAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PlayersDbContext>();
        await db.Database.MigrateAsync(cancellationToken);
    }

    /// <summary>Part of the --seed step, Development only (checked in Api).</summary>
    public static async Task SeedPlayersAsync(
        this IServiceProvider services, IReadOnlyList<Guid> userIds, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        await DevelopmentSeed.RunAsync(
            scope.ServiceProvider.GetRequiredService<PlayersDbContext>(),
            scope.ServiceProvider.GetRequiredService<IFileStorage>(),
            userIds,
            scope.ServiceProvider.GetRequiredService<IOptions<PlayersOptions>>().Value,
            scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow(),
            cancellationToken);
    }

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__EFMigrationsHistory", Schema))
            .UseSnakeCaseNamingConvention();
}
