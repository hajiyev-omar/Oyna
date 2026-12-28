using Access;
using Players.Contracts;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Access.</summary>
public static class PlayerSelfieAcceptedHandler
{
    public static Task Handle(PlayerSelfieAcceptedV1 message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        AccessModule.HandlePlayerSelfieAcceptedAsync(scopes, message, cancellationToken);
}
