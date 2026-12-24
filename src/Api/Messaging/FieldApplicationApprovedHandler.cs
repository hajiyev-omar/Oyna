using Fields.Contracts;
using Identity;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Identity.</summary>
public static class FieldApplicationApprovedHandler
{
    public static Task Handle(
        FieldApplicationApprovedV1 message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        IdentityModule.HandleFieldApplicationApprovedAsync(scopes, message, cancellationToken);
}
