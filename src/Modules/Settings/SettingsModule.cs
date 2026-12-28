using Common.Endpoints;
using Common.Messaging;
using FluentValidation;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Settings.Contracts;
using Settings.Data;
using Settings.Facade;

namespace Settings;

/// <summary>Platform settings of A-16. Other modules read them through <see cref="ISettingsQueries"/>.</summary>
public static class SettingsModule
{
    internal const string Schema = "settings";

    public static IServiceCollection AddSettings(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
                               ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured.");

        services.AddDbContext<SettingsDbContext>(options => ConfigureDbContext(options, connectionString));
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ISettingsQueries, SettingsQueries>();

        services.AddModuleHandlers(typeof(SettingsModule).Assembly);
        services.AddValidatorsFromAssembly(typeof(SettingsModule).Assembly, includeInternalTypes: true);

        return services;
    }

    public static IEndpointRouteBuilder MapSettings(this IEndpointRouteBuilder app) =>
        app.MapModuleEndpoints(typeof(SettingsModule).Assembly);

    /// <summary>Applies pending migrations of this module. Called only from the separate --migrate step.</summary>
    public static async Task MigrateSettingsAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SettingsDbContext>();
        await db.Database.MigrateAsync(cancellationToken);
    }

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, pg => pg.MigrationsHistoryTable("__EFMigrationsHistory", Schema))
            .UseSnakeCaseNamingConvention();
}
