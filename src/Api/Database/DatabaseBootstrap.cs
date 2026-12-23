using Api.Messaging;
using Bookings;
using Identity;
using Microsoft.EntityFrameworkCore;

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
        await services.MigrateBookingsAsync(cancellationToken);
        await services.MigrateMessagingAsync();
    }
}
