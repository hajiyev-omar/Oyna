using Championships;
using Fields.Contracts;
using Matches;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Matches and Championships; a retry repeats both.</summary>
public static class FieldDetailsChangedHandler
{
    public static async Task Handle(FieldDetailsChangedV1 message, IServiceScopeFactory scopes, CancellationToken cancellationToken)
    {
        await MatchesModule.HandleFieldDetailsChangedAsync(scopes, message, cancellationToken);
        await ChampionshipsModule.HandleFieldDetailsChangedAsync(scopes, message, cancellationToken);
    }
}
