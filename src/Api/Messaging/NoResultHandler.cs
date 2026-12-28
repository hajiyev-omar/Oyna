using Matches;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Matches.</summary>
public static class NoResultHandler
{
    public static Task Handle(MatchesModule.NoResult message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        MatchesModule.HandleNoResultAsync(scopes, message, cancellationToken);
}
