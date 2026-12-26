using Access.Contracts;
using Access.Data;
using Access.Facade;
using Common.Endpoints;
using Common.Messaging;
using FluentValidation;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Access;

/// <summary>Staff, tickets and entries. Needs <c>AddFields</c>, <c>AddIdentity</c>, <c>AddMatches</c>, <c>AddPlayers</c> and
/// <c>AddSettings</c>.</summary>
public static class AccessModule
{
    internal const string Schema = "access";

    public static IServiceCollection AddAccess(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
                               ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured.");

        services.AddDbContext<AccessDbContext>(options => ConfigureDbContext(options, connectionString));
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IAccessQueries, AccessQueries>();

        services.AddModuleHandlers(typeof(AccessModule).Assembly);
        services.AddValidatorsFromAssembly(typeof(AccessModule).Assembly, includeInternalTypes: true);

        return services;
    }

    public static IEndpointRouteBuilder MapAccess(this IEndpointRouteBuilder app) =>
        app.MapModuleEndpoints(typeof(AccessModule).Assembly);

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
