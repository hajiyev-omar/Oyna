using System.Security.Claims;
using System.Text.Encodings.Web;
using Fields.Contracts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IntegrationTests.Bookings;

/// <summary>
/// The real Api over the real database. Only two things are replaced: authentication (a header-driven test scheme,
/// real Keycloak validation is not exercised) and <see cref="IFieldsQueries"/> (the Fields module does not exist yet).
/// </summary>
internal sealed class ApiFactory(PostgresFixture postgres, Dictionary<string, string?>? settings = null) : WebApplicationFactory<Program>
{
    public FakeFieldsQueries Fields { get; } = new();

    /// <summary>Everything the host logged at Error level: unexpected exceptions that clients only see as a bare 500.</summary>
    public System.Collections.Concurrent.ConcurrentQueue<string> Errors { get; } = new();

    protected override IHost CreateHost(IHostBuilder builder)
    {
        postgres.ResetMessaging();
        return base.CreateHost(builder);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Database", postgres.ConnectionString);
        foreach (var (key, value) in settings ?? [])
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureServices(services =>
        {
            services.AddSingleton<IFieldsQueries>(Fields);
            services.AddAuthentication(TestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
            });
            services.AddLogging(logging => logging
                .SetMinimumLevel(LogLevel.Warning)
                .AddProvider(new ErrorCollector(Errors)));
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        TestPools.Release();
    }

    public HttpClient ClientFor(Guid? userId, params string[] roles)
    {
        var client = CreateClient();
        if (userId is { } id)
        {
            client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, id.ToString());
            client.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, string.Join(',', roles));
        }

        return client;
    }
}

internal sealed class TestAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Test";
    public const string UserHeader = "X-Test-User";
    public const string RolesHeader = "X-Test-Roles";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(UserHeader, out var user))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var claims = new List<Claim> { new("sub", user.ToString()) };
        claims.AddRange(Request.Headers[RolesHeader].ToString()
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(role => new Claim(ClaimTypes.Role, role)));

        var identity = new ClaimsIdentity(claims, SchemeName);
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}

internal sealed class ErrorCollector(System.Collections.Concurrent.ConcurrentQueue<string> sink) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new Collector(categoryName, sink);

    public void Dispose()
    {
    }

    private sealed class Collector(string category, System.Collections.Concurrent.ConcurrentQueue<string> sink) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            // EF logs every failed command as an error, including constraint violations the handler turns into
            // domain errors. Only exceptions that reached the exception handler explain a 500.
            if (IsEnabled(logLevel) && exception is not null && category.Contains("ExceptionHandler"))
            {
                var chain = new List<string>();
                for (var e = exception; e is not null; e = e.InnerException)
                {
                    chain.Add($"{e.GetType().Name}: {e.Message.Split('\n')[0]}");
                }

                sink.Enqueue(string.Join(" <- ", chain));
            }
        }
    }
}
