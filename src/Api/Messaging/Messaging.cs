using JasperFx;
using Wolverine;
using Wolverine.EntityFrameworkCore;
using Wolverine.ErrorHandling;
using Wolverine.Persistence.Durability;
using Wolverine.Postgresql;

namespace Api.Messaging;

/// <summary>
/// Wolverine for the whole process: EF Core transactional outbox, durable local queues, scheduled messages.
/// Envelopes live in the infrastructure schema <c>wolverine</c> (the one exception to schema-per-module, CLAUDE.md),
/// created only by <c>--migrate</c>.
/// </summary>
internal static class Messaging
{
    public const string Schema = "wolverine";

    /// <summary>Shared by Program and the integration tests, so both run the same configuration.</summary>
    /// <param name="solo">
    /// One node, no leader election (<c>Messaging:Solo</c>, default true): the diploma runs a single instance.
    /// Set <c>Messaging:Solo=false</c> (Balanced) before running more than one instance: Solo assumes it owns every
    /// stored envelope. Balanced also leaves a leader-election connection open per stopped host, which matters only
    /// where one process starts many hosts (tests).
    /// </param>
    public static void Configure(WolverineOptions options, string connectionString, bool solo = true)
    {
        if (solo)
        {
            options.Durability.Mode = DurabilityMode.Solo;
        }

        options.PersistMessagesWithPostgresql(connectionString, Schema);
        options.AutoBuildMessageStorageOnStartup = AutoCreate.None;
        options.UseEntityFrameworkCoreTransactions();
        options.Policies.UseDurableLocalQueues();

        // Consumers are idempotent, so a failed one is tried again before it goes to the dead letters.
        options.Policies.OnAnyException().RetryWithCooldown(
            TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5));

        // The entry assembly is the test host under WebApplicationFactory, so Api's handlers are named explicitly.
        options.Discovery.IncludeAssembly(typeof(Messaging).Assembly);
    }

    public static IHostBuilder UseOynaMessaging(this IHostBuilder host, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
                               ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured.");
        var solo = configuration.GetValue("Messaging:Solo", defaultValue: true);
        return host.UseWolverine(options => Configure(options, connectionString, solo));
    }

    /// <summary>Part of the --migrate step: creates or updates the envelope tables in <see cref="Schema"/>.</summary>
    public static Task MigrateMessagingAsync(this IServiceProvider services) =>
        services.GetRequiredService<IMessageStore>().Admin.MigrateAsync();
}
