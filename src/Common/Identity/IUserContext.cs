using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Common.Identity;

public interface IUserContext
{
    Guid UserId { get; }

    bool IsInRole(string role);
}

internal sealed class UserContext(IHttpContextAccessor accessor) : IUserContext
{
    public Guid UserId
    {
        get
        {
            var user = accessor.HttpContext?.User
                       ?? throw new InvalidOperationException("There is no authenticated user in this scope.");
            var subject = user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier);

            return Guid.TryParse(subject, out var id)
                ? id
                : throw new InvalidOperationException("The user token has no valid subject.");
        }
    }

    public bool IsInRole(string role) => accessor.HttpContext?.User.IsInRole(role) ?? false;
}

public static class IdentityRegistration
{
    public static IServiceCollection AddUserContext(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<IUserContext, UserContext>();
        return services;
    }
}
