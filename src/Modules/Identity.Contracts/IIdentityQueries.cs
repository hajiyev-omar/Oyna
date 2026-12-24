namespace Identity.Contracts;

/// <summary>Read-only facade of Identity.</summary>
public interface IIdentityQueries
{
    /// <summary>
    /// Whether an access token with this session version still counts: the user exists, is not blocked now and no
    /// block, phone change or role change came after the token. Asked on every authenticated request.
    /// </summary>
    Task<bool> IsSessionCurrentAsync(Guid userId, int sessionVersion, CancellationToken cancellationToken);
}
