using Access;
using Matches.Contracts;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Access.</summary>
public static class SeatTakenHandler
{
    public static Task Handle(SeatTakenV1 message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        AccessModule.HandleSeatTakenAsync(scopes, message, cancellationToken);
}
