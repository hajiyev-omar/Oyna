using Access.Contracts;
using Identity;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Identity.</summary>
public static class StaffChangedHandler
{
    public static Task Handle(StaffChangedV1 message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        IdentityModule.HandleStaffChangedAsync(scopes, message, cancellationToken);
}
