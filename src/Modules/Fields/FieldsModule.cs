using Common.Endpoints;
using Common.Files;
using Common.Messaging;
using Fields.Contracts;
using Fields.Data;
using Fields.Facade;
using Fields.Features;
using Fields.Features.Settings;
using FluentValidation;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fields;

/// <summary>Complexes, fields, hours and prices, and the applications they come from. Needs <c>AddFileStorage</c>.</summary>
public static class FieldsModule
{
    internal const string Schema = "fields";

    public static IServiceCollection AddFields(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
                               ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured.");

        services.AddDbContext<FieldsDbContext>(options => ConfigureDbContext(options, connectionString));
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IFieldsQueries, FieldsQueries>();
        services.AddScoped<FieldSearch>();
        services.AddScoped<SettingsView>();
        services.AddScoped<FieldSettingsView>();
        services.AddScoped<PhotoFiles>();

        services.AddModuleHandlers(typeof(FieldsModule).Assembly);
        services.AddValidatorsFromAssembly(typeof(FieldsModule).Assembly, includeInternalTypes: true);

        return services;
    }

    public static IEndpointRouteBuilder MapFields(this IEndpointRouteBuilder app) =>
        app.MapModuleEndpoints(typeof(FieldsModule).Assembly);

    /// <summary>Applies pending migrations of this module. Called only from the separate --migrate step.</summary>
    public static async Task MigrateFieldsAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FieldsDbContext>();
        await db.Database.MigrateAsync(cancellationToken);
    }

    /// <summary>Part of the --seed step, Development only (checked in Api).</summary>
    public static async Task SeedFieldsAsync(
        this IServiceProvider services, Guid ownerId, IReadOnlyList<Guid> applicantIds, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FieldsDbContext>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        await DevelopmentSeed.RunAsync(db, ownerId, now, cancellationToken);
        var storage = scope.ServiceProvider.GetRequiredService<IFileStorage>();
        await ApplicationSeed.RunAsync(db, storage, applicantIds, now, cancellationToken);
        await ChangeSeed.RunAsync(db, storage, now, cancellationToken);
    }

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, pg => pg
                .MigrationsHistoryTable("__EFMigrationsHistory", Schema)
                .UseNetTopologySuite())
            .UseSnakeCaseNamingConvention();
}
