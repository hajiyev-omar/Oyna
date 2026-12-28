using Bookings.Contracts;
using Championships;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Championships.</summary>
public static class GameSlotRefusedHandler
{
    public static Task Handle(GameSlotRefusedV1 message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        ChampionshipsModule.HandleGameSlotRefusedAsync(scopes, message, cancellationToken);
}
