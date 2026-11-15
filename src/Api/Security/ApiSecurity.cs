using System.Security.Claims;
using System.Text.Json;
using System.Threading.RateLimiting;
using Common.Endpoints;
using Common.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.RateLimiting;

namespace Api.Security;

internal static class ApiSecurity
{
    /// <summary>
    /// Keycloak JWT bearer. Authority and audience come from the <c>Authentication</c> section; nothing is
    /// embedded. Keycloak puts roles into the <c>realm_access</c> claim, which the transformation flattens.
    /// </summary>
    public static IServiceCollection AddApiSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddAuthentication("Bearer")
            .AddJwtBearer("Bearer", options =>
            {
                options.Authority = configuration["Authentication:Authority"];
                options.Audience = configuration["Authentication:Audience"];
                options.RequireHttpsMetadata = configuration.GetValue("Authentication:RequireHttpsMetadata", true);
                options.MapInboundClaims = false;   // keep "sub" as "sub"
            });
        services.AddTransient<IClaimsTransformation, KeycloakRolesTransformation>();

        services.AddAuthorizationBuilder()
            .AddPolicy(Policies.Player, policy => policy.RequireAuthenticatedUser().RequireRole("player"));

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // Per user, not per IP: players share networks (stadium Wi-Fi, office NAT).
            var holdsPerMinute = configuration.GetValue("RateLimiting:SlotHoldsPerMinute", 5);
            options.AddPolicy(RateLimitPolicies.SlotHolds, context => RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirstValue("sub") ?? context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = holdsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
        });

        return services;
    }
}

internal sealed class KeycloakRolesTransformation : IClaimsTransformation
{
    public Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity is not ClaimsIdentity identity
            || identity.HasClaim(c => c.Type == ClaimTypes.Role)
            || principal.FindFirstValue("realm_access") is not { } realmAccess)
        {
            return Task.FromResult(principal);
        }

        using var document = JsonDocument.Parse(realmAccess);
        if (document.RootElement.TryGetProperty("roles", out var roles) && roles.ValueKind == JsonValueKind.Array)
        {
            foreach (var role in roles.EnumerateArray().Select(r => r.GetString()).OfType<string>())
            {
                identity.AddClaim(new Claim(ClaimTypes.Role, role));
            }
        }

        return Task.FromResult(principal);
    }
}
