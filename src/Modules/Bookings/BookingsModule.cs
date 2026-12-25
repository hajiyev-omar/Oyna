using Bookings.Contracts;
using Bookings.Data;
using Bookings.Domain;
using Bookings.Facade;
using Bookings.Timers;
using Common.Endpoints;
using Common.Messaging;
using FluentValidation;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Bookings;

public static class BookingsModule
{
    internal const string Schema = "bookings";

    /// <summary>
    /// Timer message T3, scheduled by HoldSlot. Public only because Wolverine accepts public message and handler types;
    /// it is not a contract: other modules never send it. The handler lives in Api and calls <see cref="HandleHoldExpiredAsync"/>.
    /// </summary>
    public sealed record HoldExpired(Guid BookingId);

    public static IServiceCollection AddBookings(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
                               ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured.");

        services.AddDbContext<BookingsDbContext>(options => ConfigureDbContext(options, connectionString));

        services.AddOptions<BookingsOptions>()
            .Bind(configuration.GetSection(BookingsOptions.SectionName))
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<BookingsOptions>, BookingsOptionsValidator>());
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<IBookingsQueries, BookingsQueries>();
        services.AddScoped<HoldExpiry>();
        services.AddScoped<HoldExpiredTimer>();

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

    public static IEndpointRouteBuilder MapBookings(this IEndpointRouteBuilder app) =>
        app.MapModuleEndpoints(typeof(BookingsModule).Assembly);

    /// <summary>Applies pending migrations of this module. Called only from the separate --migrate step.</summary>
    public static async Task MigrateBookingsAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingsDbContext>();
        await db.Database.MigrateAsync(cancellationToken);
    }

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__EFMigrationsHistory", Schema))
            .UseSnakeCaseNamingConvention();
}
