using Bookings.Consumers;
using Bookings.Contracts;
using Bookings.Data;
using Bookings.Facade;
using Bookings.Features.Owner;
using Bookings.Timers;
using Championships.Contracts;
using Common.Endpoints;
using Common.Messaging;
using Fields.Contracts;
using FluentValidation;
using Matches.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Settings.Contracts;
using Wolverine.EntityFrameworkCore;

namespace Bookings;

public static class BookingsModule
{
    internal const string Schema = "bookings";

    /// <summary>
    /// Timer message T3, scheduled by HoldSlot. Public only because Wolverine accepts public message and handler types;
    /// it is not a contract: other modules never send it. The handler lives in Api and calls <see cref="HandleHoldExpiredAsync"/>.
    /// </summary>
    public sealed record HoldExpired(Guid BookingId);

    /// <summary>Timer message T8, scheduled when a booking is confirmed. Public for the same reason.</summary>
    public sealed record BookingEnded(Guid BookingId);

    public static IServiceCollection AddBookings(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
                               ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured.");

        services.AddDbContext<BookingsDbContext>(options => ConfigureDbContext(options, connectionString));

        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<IBookingsQueries, BookingsQueries>();
        services.AddScoped<HoldExpiry>();
        services.AddScoped<BookingTransitions>();
        services.AddScoped<BookingCancellation>();
        services.AddScoped<OwnerGate>();
        services.AddScoped<OccupiedTime>();
        services.AddScoped<OwnDates>();
        services.AddScoped<ClosingPreview>();
        services.AddScoped<HoldExpiredTimer>();
        services.AddScoped<BookingEndedTimer>();
        services.AddScoped<MatchEventsConsumer>();
        services.AddScoped<GameSlotConsumer>();

        services.AddModuleHandlers(typeof(BookingsModule).Assembly);
        services.AddValidatorsFromAssembly(typeof(BookingsModule).Assembly, includeInternalTypes: true);

        return services;
    }

    /// <summary>Entry point for the Wolverine handler of <see cref="HoldExpired"/> in Api. True when this run expired the booking.</summary>
    public static async Task<bool> HandleHoldExpiredAsync(
        IServiceScopeFactory scopes, HoldExpired message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var timer = scope.ServiceProvider.GetRequiredService<HoldExpiredTimer>();
        return await timer.RunAsync(message.BookingId, cancellationToken);
    }

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleBookingEndedAsync(
        IServiceScopeFactory scopes, BookingEnded message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<BookingEndedTimer>().RunAsync(message.BookingId, cancellationToken);
    }

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleMatchCreatedAsync(
        IServiceScopeFactory scopes, MatchCreatedV1 message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<MatchEventsConsumer>().HandleAsync(message, cancellationToken);
    }

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleMatchCancelledAsync(
        IServiceScopeFactory scopes, MatchCancelledV1 message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<MatchEventsConsumer>().HandleAsync(message, cancellationToken);
    }

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleGameSlotRequestedAsync(
        IServiceScopeFactory scopes, GameSlotRequestedV1 message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<GameSlotConsumer>().HandleAsync(message, cancellationToken);
    }

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleGameSlotReleasedAsync(
        IServiceScopeFactory scopes, GameSlotReleasedV1 message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<GameSlotConsumer>().HandleAsync(message, cancellationToken);
    }

    public static IEndpointRouteBuilder MapBookings(this IEndpointRouteBuilder app) =>
        app.MapModuleEndpoints(typeof(BookingsModule).Assembly);

    /// <summary>Applies pending migrations of this module. Called only from the separate --migrate step.</summary>
    public static async Task MigrateBookingsAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingsDbContext>();
        await db.Database.MigrateAsync(cancellationToken);
    }

    /// <summary>
    /// Slots of the seeded matches, by the index of the match, and ordinary bookings around them. Called only from the separate --seed step.
    /// </summary>
    public static async Task<IReadOnlyList<(int Index, Guid BookingId)>> SeedBookingsAsync(
        this IServiceProvider services,
        Guid ownerId,
        IReadOnlyList<Guid> playerIds,
        IReadOnlyList<Guid> squadPlayerIds,
        CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingsDbContext>();
        var outbox = scope.ServiceProvider.GetRequiredService<IDbContextOutbox<BookingsDbContext>>();
        var fields = scope.ServiceProvider.GetRequiredService<IFieldsQueries>();
        var platform = await scope.ServiceProvider.GetRequiredService<ISettingsQueries>().GetCurrentAsync(cancellationToken);
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();

        // The matches first: they choose their slots.
        var ofMatches = await DevelopmentSeed.RunAsync(
            db, outbox, fields, platform, ownerId, [.. playerIds, .. squadPlayerIds], now, cancellationToken);
        await OwnerSeed.RunAsync(
            db, outbox, scope.ServiceProvider.GetRequiredService<HoldExpiry>(), fields, platform, ownerId, squadPlayerIds[^1], now, cancellationToken);
        await ScheduleSeed.RunAsync(db, outbox, fields, platform, playerIds, now, cancellationToken);
        return ofMatches;
    }

    /// <summary>Part of the --seed step: the hours of the seeded championship games, what <c>SeedChampionshipsAsync</c> returned.</summary>
    public static async Task SeedGameHoursAsync(
        this IServiceProvider services,
        IReadOnlyList<(Guid GameId, long RequestNo, Guid FieldId, DateTimeOffset StartsAt, DateTimeOffset EndsAt)> hours,
        CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        await GameHoursSeed.RunAsync(
            scope.ServiceProvider.GetRequiredService<BookingsDbContext>(),
            scope.ServiceProvider.GetRequiredService<IDbContextOutbox<BookingsDbContext>>(),
            scope.ServiceProvider.GetRequiredService<BookingTransitions>(),
            scope.ServiceProvider.GetRequiredService<IFieldsQueries>(),
            hours,
            scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow(),
            cancellationToken);
    }

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__EFMigrationsHistory", Schema))
            .UseSnakeCaseNamingConvention();
}
