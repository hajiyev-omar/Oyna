using Access;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Access.</summary>
public static class NoShowCheckHandler
{
    public static Task Handle(AccessModule.NoShowCheck message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        AccessModule.HandleNoShowCheckAsync(scopes, message, cancellationToken);
}
