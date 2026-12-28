using Matches;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Matches.</summary>
public static class ResultFinalHandler
{
    public static Task Handle(MatchesModule.ResultFinal message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        MatchesModule.HandleResultFinalAsync(scopes, message, cancellationToken);
}
