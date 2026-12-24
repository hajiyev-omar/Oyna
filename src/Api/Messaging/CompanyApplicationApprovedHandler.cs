using Companies.Contracts;
using Identity;

namespace Api.Messaging;

/// <summary>Public for Wolverine, see <see cref="HoldExpiredHandler"/>. The logic is in Identity.</summary>
public static class CompanyApplicationApprovedHandler
{
    public static Task Handle(
        CompanyApplicationApprovedV1 message, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
        IdentityModule.HandleCompanyApplicationApprovedAsync(scopes, message, cancellationToken);
}
