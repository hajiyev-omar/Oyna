using Access.Consumers;
using Access.Contracts;
using Access.Data;
using Access.Domain;
using Access.Facade;
using Access.Features.Scanner;
using Access.Timers;
using Bookings.Contracts;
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
using Microsoft.Extensions.Options;
using Players.Contracts;

namespace Access;

/// <summary>Staff, tickets and entries. Needs <c>AddFields</c>, <c>AddIdentity</c>, <c>AddMatches</c>, <c>AddPlayers</c> and
/// <c>AddSettings</c>.</summary>
public static class AccessModule
{
    internal const string Schema = "access";

    /// <summary>Timer: the match is over for some hours, who did not come? Public because Api handles it.</summary>
    public sealed record NoShowCheck(Guid BookingId);

    public static IServiceCollection AddAccess(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
                               ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured.");

        services.AddDbContext<AccessDbContext>(options => ConfigureDbContext(options, connectionString));

        services.AddOptions<AccessOptions>()
            .Bind(configuration.GetSection(AccessOptions.SectionName))
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<AccessOptions>, AccessOptionsValidator>());
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<TicketCodes>();

        services.AddScoped<IAccessQueries, AccessQueries>();
        services.AddScoped<StaffGate>();
        services.AddScoped<Gate>();
        services.AddScoped<ScannerDays>();
        services.AddScoped<SeatEventsConsumer>();
        services.AddScoped<BookingCompletedConsumer>();
        services.AddScoped<NoShowCheckTimer>();

        services.AddModuleHandlers(typeof(AccessModule).Assembly);
        services.AddValidatorsFromAssembly(typeof(AccessModule).Assembly, includeInternalTypes: true);

        return services;
    }

    public static IEndpointRouteBuilder MapAccess(this IEndpointRouteBuilder app) =>
        app.MapModuleEndpoints(typeof(AccessModule).Assembly);

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleSeatTakenAsync(
        IServiceScopeFactory scopes, SeatTakenV1 message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SeatEventsConsumer>().HandleAsync(message, cancellationToken);
    }

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleSeatReleasedAsync(
        IServiceScopeFactory scopes, SeatReleasedV1 message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SeatEventsConsumer>().HandleAsync(message, cancellationToken);
    }

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandlePlayerSelfieAcceptedAsync(
        IServiceScopeFactory scopes, PlayerSelfieAcceptedV1 message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SeatEventsConsumer>().HandleAsync(message, cancellationToken);
    }

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleBookingCompletedAsync(
        IServiceScopeFactory scopes, BookingCompletedV1 message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<BookingCompletedConsumer>().HandleAsync(message, cancellationToken);
    }

    /// <summary>Entry point for the Wolverine handler in Api.</summary>
    public static async Task HandleNoShowCheckAsync(
        IServiceScopeFactory scopes, NoShowCheck message, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<NoShowCheckTimer>().RunAsync(message.BookingId, cancellationToken);
    }

    /// <summary>Staff, tickets and a few entries. Called only from the separate --seed step.</summary>
    public static async Task SeedAccessAsync(
        this IServiceProvider services,
        Guid ownerId,
        IReadOnlyList<Guid> playerIds,
        IReadOnlyList<(Guid MatchId, IReadOnlyList<Guid> Missed)> scanned,
        CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        await DevelopmentSeed.RunAsync(
            scope.ServiceProvider.GetRequiredService<AccessDbContext>(),
            scope.ServiceProvider.GetRequiredService<SeatEventsConsumer>(),
            scope.ServiceProvider.GetRequiredService<IFieldsQueries>(),
            scope.ServiceProvider.GetRequiredService<IMatchesQueries>(),
            ownerId,
            playerIds,
            scanned,
            scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow(),
            cancellationToken);
    }

    /// <summary>Before the host of the --seed step starts: the seeded matches that are over give nobody a no-show any more.</summary>
    public static async Task SettleSeededMatchesAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        await DevelopmentSeed.SettleAsync(
            scope.ServiceProvider.GetRequiredService<AccessDbContext>(),
            scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow(),
            cancellationToken);
    }

    /// <summary>Applies pending migrations of this module. Called only from the separate --migrate step.</summary>
    public static async Task MigrateAccessAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccessDbContext>();
        await db.Database.MigrateAsync(cancellationToken);
    }

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__EFMigrationsHistory", Schema))
            .UseSnakeCaseNamingConvention();
}
