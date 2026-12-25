using Matches;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Matches.</summary>
public static class GatheringEndedHandler
{
    public static Task Handle(MatchesModule.GatheringEnded message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        MatchesModule.HandleGatheringEndedAsync(scopes, message, cancellationToken);
}
