using Api.Database;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Hosting;
using Shouldly;

namespace IntegrationTests.Api;

/// <summary>
/// The real Program in Development, with nothing replaced: the container is validated on build there, so a service
/// no module registers (IFieldsQueries before Fields existed) fails the start and the --migrate step.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class DevelopmentStartupTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Program_should_build_in_Development_and_run_the_migrate_step_twice()
    {
        await using var factory = new DevelopmentFactory(postgres);

        var services = factory.Services;   // builds the host: ValidateOnBuild runs here

        await services.MigrateAllAsync(CancellationToken.None);
        await services.MigrateAllAsync(CancellationToken.None);
        services.ShouldNotBeNull();
    }
}

/// <summary>The real Program in Development with nothing replaced, over the test database.</summary>
internal sealed class DevelopmentFactory(PostgresFixture postgres) : WebApplicationFactory<Program>
{
    protected override IHost CreateHost(IHostBuilder builder)
    {
        postgres.ResetMessaging();
        return base.CreateHost(builder);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Development);
        builder.UseSetting("ConnectionStrings:Database", postgres.ConnectionString);
        foreach (var (key, value) in TestSecrets.Settings)
        {
            builder.UseSetting(key, value);
        }
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        TestPools.Release();
    }
}
