using Matches;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Matches.</summary>
public static class ScoreTimeoutHandler
{
    public static Task Handle(MatchesModule.ScoreTimeout message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        MatchesModule.HandleScoreTimeoutAsync(scopes, message, cancellationToken);
}
