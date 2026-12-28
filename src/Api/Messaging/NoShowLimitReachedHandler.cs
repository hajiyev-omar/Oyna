using Access.Contracts;
using Identity;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Identity.</summary>
public static class NoShowLimitReachedHandler
{
    public static Task Handle(NoShowLimitReachedV1 message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        IdentityModule.HandleNoShowLimitReachedAsync(scopes, message, cancellationToken);
}
