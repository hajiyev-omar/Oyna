using Championships.Contracts;
using Teams;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Teams.</summary>
public static class GameResultChangedHandler
{
    public static Task Handle(GameResultChangedV1 message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        TeamsModule.HandleGameResultChangedAsync(scopes, message, cancellationToken);
}
