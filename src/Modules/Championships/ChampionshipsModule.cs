using Bookings.Contracts;
using Championships.Contracts;
using Championships.Consumers;
using Championships.Data;
using Championships.Facade;
using Championships.Features;
using Championships.Features.Admin;
using Championships.Timers;
using Common.Endpoints;
using Common.Messaging;
using Fields.Contracts;
using FluentValidation;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Teams.Contracts;
using Wolverine.EntityFrameworkCore;

namespace Championships;

/// <summary>
/// Championships, applications of teams, groups and games. Needs <c>AddTeams</c>, <c>AddPlayers</c>, <c>AddFields</c>, <c>AddBookings</c>
/// and <c>AddIdentity</c>.
/// </summary>
public static class ChampionshipsModule
{
    internal const string Schema = "championships";

    /// <summary>
    /// Timer message, scheduled by <c>ChampionshipStore</c>. Public only because Wolverine accepts public message types, see
    /// <c>BookingsModule.HoldExpired</c>.
    /// </summary>
    public sealed record DateReached(Guid ChampionshipId);

    public static IServiceCollection AddChampionships(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
                               ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured.");

        services.AddDbContext<ChampionshipsDbContext>(options => ConfigureDbContext(options, connectionString));
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<IChampionshipsQueries, ChampionshipsQueries>();
        services.AddScoped<ChampionshipStore>();
        services.AddScoped<GameStore>();
        services.AddScoped<ChampionshipViews>();
        services.AddScoped<GameViews>();
        services.AddScoped<AdminApplications>();
        services.AddScoped<DateReachedTimer>();
        services.AddScoped<GameSlotAnswerConsumer>();
        services.AddScoped<FieldDetailsConsumer>();

        services.AddModuleHandlers(typeof(ChampionshipsModule).Assembly);
        services.AddValidatorsFromAssembly(typeof(ChampionshipsModule).Assembly, includeInternalTypes: true);

        return services;
    }

    public static IEndpointRouteBuilder MapChampionships(this IEndpointRouteBuilder app) =>
        app.MapModuleEndpoints(typeof(ChampionshipsModule).Assembly);

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleDateReachedAsync(
        IServiceScopeFactory scopes, DateReached message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DateReachedTimer>().RunAsync(message.ChampionshipId, cancellationToken);
    }

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleGameSlotTakenAsync(
        IServiceScopeFactory scopes, GameSlotTakenV1 message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<GameSlotAnswerConsumer>().HandleAsync(message, cancellationToken);
    }

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleGameSlotRefusedAsync(
        IServiceScopeFactory scopes, GameSlotRefusedV1 message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<GameSlotAnswerConsumer>().HandleAsync(message, cancellationToken);
    }

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleFieldDetailsChangedAsync(
        IServiceScopeFactory scopes, FieldDetailsChangedV1 message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<FieldDetailsConsumer>().HandleAsync(message, cancellationToken);
    }

    /// <summary>Applies pending migrations of this module. Called only from the separate --migrate step.</summary>
    public static async Task MigrateChampionshipsAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ChampionshipsDbContext>().Database.MigrateAsync(cancellationToken);
    }

    /// <summary>Part of the --seed step, Development only (checked in Api).</summary>
    /// <param name="teamIds">What <c>SeedTeamsAsync</c> returned.</param>
    /// <returns>The hours of the games, for <c>SeedGameHoursAsync</c>.</returns>
    public static async Task<IReadOnlyList<(Guid GameId, long RequestNo, Guid FieldId, DateTimeOffset StartsAt, DateTimeOffset EndsAt)>> SeedChampionshipsAsync(
        this IServiceProvider services, IReadOnlyList<Guid> teamIds, IReadOnlyList<Guid> playerIds, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        return await DevelopmentSeed.RunAsync(
            scope.ServiceProvider.GetRequiredService<ChampionshipsDbContext>(),
            scope.ServiceProvider.GetRequiredService<IDbContextOutbox<ChampionshipsDbContext>>(),
            scope.ServiceProvider.GetRequiredService<ITeamsQueries>(),
            scope.ServiceProvider.GetRequiredService<IFieldsQueries>(),
            scope.ServiceProvider.GetRequiredService<IBookingsQueries>(),
            teamIds,
            playerIds,
            scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow(),
            cancellationToken);
    }

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__EFMigrationsHistory", Schema))
            .UseSnakeCaseNamingConvention();
}
