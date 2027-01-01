using Bookings.Contracts;
using Common.Endpoints;
using Common.Messaging;
using Fields.Contracts;
using FluentValidation;
using Identity.Contracts;
using Matches.Consumers;
using Matches.Contracts;
using Matches.Data;
using Matches.Domain;
using Matches.Facade;
using Matches.Timers;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Players.Contracts;
using Settings.Contracts;
using Wolverine.EntityFrameworkCore;

namespace Matches;

/// <summary>Matches, seats, captains and requests. Needs <c>AddBookings</c>, <c>AddFields</c>, <c>AddPlayers</c>,
/// <c>AddTeams</c> and <c>AddSettings</c>.</summary>
public static class MatchesModule
{
    internal const string Schema = "matches";

    /// <summary>
    /// Timer message, scheduled by CreateMatch. Public only because Wolverine accepts public message types, see
    /// <c>BookingsModule.HoldExpired</c>.
    /// </summary>
    public sealed record GatheringEnded(Guid MatchId);

    /// <summary>Timer message: nobody has sent a score.</summary>
    public sealed record NoResult(Guid MatchId);

    /// <summary>Timer message: the second captain is silent.</summary>
    public sealed record ScoreTimeout(Guid MatchId);

    /// <summary>Timer message: the time for disputes and late entries is over.</summary>
    public sealed record ResultFinal(Guid MatchId);

    public static IServiceCollection AddMatches(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
                               ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured.");

        services.AddDbContext<MatchesDbContext>(options => ConfigureDbContext(options, connectionString));

        services.AddOptions<MatchesOptions>()
            .Bind(configuration.GetSection(MatchesOptions.SectionName))
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<MatchesOptions>, MatchesOptionsValidator>());
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(Random.Shared);

        services.AddScoped<IMatchesQueries, MatchesQueries>();
        services.AddScoped<MatchStore>();
        services.AddScoped<ResultStore>();
        services.AddScoped<Admission>();
        services.AddScoped<GatheringEndedTimer>();
        services.AddScoped<ResultTimers>();
        services.AddScoped<BookingEventsConsumer>();
        services.AddScoped<UserBlockedConsumer>();
        services.AddScoped<FieldDetailsConsumer>();

        services.AddModuleHandlers(typeof(MatchesModule).Assembly);
        services.AddValidatorsFromAssembly(typeof(MatchesModule).Assembly, includeInternalTypes: true);

        return services;
    }

    public static IEndpointRouteBuilder MapMatches(this IEndpointRouteBuilder app) =>
        app.MapModuleEndpoints(typeof(MatchesModule).Assembly);

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleGatheringEndedAsync(
        IServiceScopeFactory scopes, GatheringEnded message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<GatheringEndedTimer>().RunAsync(message.MatchId, cancellationToken);
    }

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static Task HandleNoResultAsync(IServiceScopeFactory scopes, NoResult message, CancellationToken cancellationToken) =>
        RunResultTimerAsync(scopes, message.MatchId, ResultDeadline.NoResult, cancellationToken);

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static Task HandleScoreTimeoutAsync(
        IServiceScopeFactory scopes, ScoreTimeout message, CancellationToken cancellationToken) =>
        RunResultTimerAsync(scopes, message.MatchId, ResultDeadline.ScoreTimeout, cancellationToken);

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static Task HandleResultFinalAsync(
        IServiceScopeFactory scopes, ResultFinal message, CancellationToken cancellationToken) =>
        RunResultTimerAsync(scopes, message.MatchId, ResultDeadline.ResultFinal, cancellationToken);

    private static async Task RunResultTimerAsync(
        IServiceScopeFactory scopes, Guid matchId, ResultDeadline deadline, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ResultTimers>().RunAsync(matchId, deadline, cancellationToken);
    }

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleBookingCancelledAsync(
        IServiceScopeFactory scopes, BookingCancelledV1 message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<BookingEventsConsumer>().HandleAsync(message, cancellationToken);
    }

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleBookingExpiredAsync(
        IServiceScopeFactory scopes, BookingExpiredV1 message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<BookingEventsConsumer>().HandleAsync(message, cancellationToken);
    }

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleBookingCompletedAsync(
        IServiceScopeFactory scopes, BookingCompletedV1 message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<BookingEventsConsumer>().HandleAsync(message, cancellationToken);
    }

    /// <summary>Applies pending migrations of this module. Called only from the separate --migrate step.</summary>
    public static async Task MigrateMatchesAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MatchesDbContext>();
        await db.Database.MigrateAsync(cancellationToken);
    }

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleFieldDetailsChangedAsync(
        IServiceScopeFactory scopes, FieldDetailsChangedV1 message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<FieldDetailsConsumer>().HandleAsync(message, cancellationToken);
    }

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleUserBlockedAsync(
        IServiceScopeFactory scopes, UserBlockedV1 message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<UserBlockedConsumer>().HandleAsync(message, cancellationToken);
    }

    /// <summary>Matches on the seeded bookings. Called only from the separate --seed step.</summary>
    /// <returns>Matches that were scanned, with the players who did not come: for Access.</returns>
    public static async Task<IReadOnlyList<(Guid MatchId, IReadOnlyList<Guid> Missed)>> SeedMatchesAsync(
        this IServiceProvider services,
        IReadOnlyList<(int Index, Guid BookingId)> bookings,
        IReadOnlyList<Guid> playerIds,
        CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        return await DevelopmentSeed.RunAsync(
            scope.ServiceProvider.GetRequiredService<MatchesDbContext>(),
            scope.ServiceProvider.GetRequiredService<IDbContextOutbox<MatchesDbContext>>(),
            scope.ServiceProvider.GetRequiredService<IBookingsQueries>(),
            scope.ServiceProvider.GetRequiredService<IFieldsQueries>(),
            scope.ServiceProvider.GetRequiredService<IPlayersQueries>(),
            await scope.ServiceProvider.GetRequiredService<ISettingsQueries>().GetCurrentAsync(cancellationToken),
            bookings,
            playerIds,
            scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow(),
            cancellationToken);
    }

    /// <summary>Scores and disputes of the seeded matches, after Access knows who entered. Only for the --seed step.</summary>
    public static async Task SeedResultsAsync(
        this IServiceProvider services,
        IReadOnlyList<(int Index, Guid BookingId)> bookings,
        IReadOnlyList<Guid> playerIds,
        CancellationToken cancellationToken)
    {
        foreach (var booking in bookings)
        {
            await using var scope = services.CreateAsyncScope();
            await DevelopmentSeed.AddResultAsync(
                scope.ServiceProvider.GetRequiredService<MatchesDbContext>(),
                scope.ServiceProvider.GetRequiredService<ResultStore>(),
                booking,
                playerIds,
                scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow(),
                cancellationToken);
        }
    }

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, pg => pg
                .MigrationsHistoryTable("__EFMigrationsHistory", Schema)
                .UseNetTopologySuite())
            .UseSnakeCaseNamingConvention();
}
