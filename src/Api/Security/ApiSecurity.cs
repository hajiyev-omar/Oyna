using System.Globalization;
using System.Threading.RateLimiting;
using Common.Endpoints;
using Common.Identity;
using Identity.Contracts;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Api.Security;

internal static class ApiSecurity
{
    public const string WebCorsPolicy = "web";

    /// <summary>
    /// Validates the access tokens the Identity module signs (HS256, section <c>Jwt</c>), defines one policy per role,
    /// the rate limits and CORS for the web clients.
    /// </summary>
    public static IServiceCollection AddApiSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtOptions>().Bind(configuration.GetSection(JwtOptions.SectionName)).ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>());

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>, TimeProvider>((options, jwt, clock) =>
            {
                options.Events = new JwtBearerEvents { OnTokenValidated = RequireCurrentSessionAsync };
                var settings = jwt.Value;
                options.MapInboundClaims = false;   // keep "sub" and "role" as they are
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = settings.Issuer,
                    ValidAudience = settings.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(settings.KeyBytes()),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    NameClaimType = "sub",
                    RoleClaimType = "role",
                    ClockSkew = TimeSpan.FromSeconds(30),
                    // Lifetime by TimeProvider, so tests can move the clock past the 15 minutes.
                    LifetimeValidator = (notBefore, expires, _, parameters) =>
                    {
                        var now = clock.GetUtcNow().UtcDateTime;
                        return (notBefore is null || notBefore <= now + parameters.ClockSkew)
                               && expires is not null && expires > now - parameters.ClockSkew;
                    },
                };
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(Policies.Player, policy => policy.RequireAuthenticatedUser().RequireRole(Roles.Player))
            .AddPolicy(Policies.Owner, policy => policy.RequireAuthenticatedUser().RequireRole(Roles.Owner))
            .AddPolicy(Policies.Staff, policy => policy.RequireAuthenticatedUser().RequireRole(Roles.Staff))
            .AddPolicy(Policies.CompanyHr, policy => policy.RequireAuthenticatedUser().RequireRole(Roles.CompanyHr))
            .AddPolicy(Policies.Admin, policy => policy.RequireAuthenticatedUser().RequireRole(Roles.Admin))
            .AddPolicy(Policies.OwnerSide, policy => policy.RequireAuthenticatedUser().RequireRole(Roles.Owner, Roles.Staff));

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = WriteRejectionAsync;

            // Per user, not per IP: players share networks (stadium Wi-Fi, office NAT).
            var holdsPerMinute = configuration.GetValue("RateLimiting:SlotHoldsPerMinute", 5);
            options.AddPolicy(RateLimitPolicies.SlotHolds, context => RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirst("sub")?.Value ?? IpOf(context),
                _ => PerMinute(holdsPerMinute)));

            var uploadsPerMinute = configuration.GetValue("RateLimiting:UploadsPerMinute", 30);
            options.AddPolicy(RateLimitPolicies.Uploads, context => RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirst("sub")?.Value ?? IpOf(context),
                _ => PerMinute(uploadsPerMinute)));

            var friendRequestsPerMinute = configuration.GetValue("RateLimiting:FriendRequestsPerMinute", 20);
            options.AddPolicy(RateLimitPolicies.FriendRequests, context => RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirst("sub")?.Value ?? IpOf(context),
                _ => PerMinute(friendRequestsPerMinute)));

            var teamRequestsPerMinute = configuration.GetValue("RateLimiting:TeamRequestsPerMinute", 20);
            options.AddPolicy(RateLimitPolicies.TeamRequests, context => RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirst("sub")?.Value ?? IpOf(context),
                _ => PerMinute(teamRequestsPerMinute)));

            var matchRequestsPerMinute = configuration.GetValue("RateLimiting:MatchRequestsPerMinute", 20);
            options.AddPolicy(RateLimitPolicies.MatchRequests, context => RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirst("sub")?.Value ?? IpOf(context),
                _ => PerMinute(matchRequestsPerMinute)));

            var forumPostsPerMinute = configuration.GetValue("RateLimiting:ForumPostsPerMinute", 10);
            options.AddPolicy(RateLimitPolicies.ForumPosts, context => RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirst("sub")?.Value ?? IpOf(context),
                _ => PerMinute(forumPostsPerMinute)));

            // A full match passes the gate in a few minutes, with repeats and refusals.
            var scansPerMinute = configuration.GetValue("RateLimiting:ScansPerMinute", 120);
            options.AddPolicy(RateLimitPolicies.Scans, context => RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirst("sub")?.Value ?? IpOf(context),
                _ => PerMinute(scansPerMinute)));

            var inviteCodesPerMinute = configuration.GetValue("RateLimiting:InviteCodesPerIpPerMinute", 60);
            options.AddPolicy(RateLimitPolicies.InviteCodes, context =>
                RateLimitPartition.GetFixedWindowLimiter(IpOf(context), _ => PerMinute(inviteCodesPerMinute)));

            // Before sign-in there is no user: per IP. Generous, because of shared networks; the exact limits
            // are per number, in Identity.
            var codesPerMinute = configuration.GetValue("RateLimiting:AuthCodesPerIpPerMinute", 20);
            options.AddPolicy(RateLimitPolicies.AuthCodes, context =>
                RateLimitPartition.GetFixedWindowLimiter(IpOf(context), _ => PerMinute(codesPerMinute)));

            var verifiesPerMinute = configuration.GetValue("RateLimiting:AuthVerifiesPerIpPerMinute", 30);
            options.AddPolicy(RateLimitPolicies.AuthVerify, context =>
                RateLimitPartition.GetFixedWindowLimiter(IpOf(context), _ => PerMinute(verifiesPerMinute)));
        });

        // The web apps send the refresh cookie, so the origins are listed explicitly (no wildcard with credentials).
        var origins = configuration.GetSection("Cors:WebOrigins").Get<string[]>() ?? [];
        services.AddCors(options => options.AddPolicy(WebCorsPolicy, policy => policy
            .WithOrigins(origins)
            .AllowCredentials()
            .WithHeaders("Content-Type", "Authorization", "X-Requested-With")
            .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")));

        return services;
    }

    /// <summary>
    /// A signed, unexpired token is not enough: a block, a phone change or a role change ends it at once. One lookup by
    /// primary key per authenticated request.
    /// </summary>
    private static async Task RequireCurrentSessionAsync(TokenValidatedContext context)
    {
        var identity = context.HttpContext.RequestServices.GetRequiredService<IIdentityQueries>();
        if (!Guid.TryParse(context.Principal?.FindFirst("sub")?.Value, out var userId)
            || !int.TryParse(context.Principal?.FindFirst(JwtOptions.SessionVersionClaim)?.Value,
                NumberStyles.None, CultureInfo.InvariantCulture, out var version)
            || !await identity.IsSessionCurrentAsync(userId, version, context.HttpContext.RequestAborted))
        {
            context.Fail("The session has ended.");
        }
    }

    private static string IpOf(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static FixedWindowRateLimiterOptions PerMinute(int permits) => new()
    {
        PermitLimit = permits,
        Window = TimeSpan.FromMinutes(1),
        QueueLimit = 0,
    };

    /// <summary>Auth routes answer with the contract's problem body (docs/api/auth.yaml); others keep a bare 429.</summary>
    private static async ValueTask WriteRejectionAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var response = context.HttpContext.Response;
        var retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait) ? wait : TimeSpan.FromMinutes(1);
        response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);

        if (context.HttpContext.Request.Path.StartsWithSegments("/api/v1/auth"))
        {
            await Results.Problem(
                    title: "Identity.TooManyRequests",
                    detail: "Too many requests. Try again later.",
                    statusCode: StatusCodes.Status429TooManyRequests,
                    extensions: new Dictionary<string, object?> { ["code"] = "Identity.TooManyRequests" })
                .ExecuteAsync(context.HttpContext);
        }
    }
}
