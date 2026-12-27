using Matches.Contracts;
using Players;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Players.</summary>
public static class MatchResultFinalizedHandler
{
    public static Task Handle(MatchResultFinalizedV1 message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        PlayersModule.HandleMatchResultFinalizedAsync(scopes, message, cancellationToken);
}
