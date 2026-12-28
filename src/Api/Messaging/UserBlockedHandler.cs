using Identity.Contracts;
using Matches;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Matches.</summary>
public static class UserBlockedHandler
{
    public static Task Handle(UserBlockedV1 message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        MatchesModule.HandleUserBlockedAsync(scopes, message, cancellationToken);
}
