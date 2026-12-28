using Bookings;
using Championships.Contracts;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Bookings.</summary>
public static class GameSlotRequestedHandler
{
    public static Task Handle(GameSlotRequestedV1 message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        BookingsModule.HandleGameSlotRequestedAsync(scopes, message, cancellationToken);
}
