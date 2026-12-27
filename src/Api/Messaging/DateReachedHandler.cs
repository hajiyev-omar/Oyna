using Championships;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Championships.</summary>
public static class DateReachedHandler
{
    public static Task Handle(ChampionshipsModule.DateReached message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        ChampionshipsModule.HandleDateReachedAsync(scopes, message, cancellationToken);
}
