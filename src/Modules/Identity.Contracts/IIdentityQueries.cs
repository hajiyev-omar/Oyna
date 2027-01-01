namespace Identity.Contracts;

/// <summary>Read-only facade of Identity.</summary>
public interface IIdentityQueries
{
    /// <summary>
    /// Whether an access token with this session version still counts: the user exists, is not blocked now and no
    /// block, phone change or role change came after the token. Asked on every authenticated request.
    /// </summary>
    Task<bool> IsSessionCurrentAsync(Guid userId, int sessionVersion, CancellationToken cancellationToken);

    /// <summary>The number the user signs in with now. Null when there is no such user.</summary>
    Task<string?> GetPhoneAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>For showing it to somebody else: <c>+994 55 ••• •• 07</c>. Null when there is no such user.</summary>
    Task<string?> GetMaskedPhoneAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Which of the users are blocked at this moment, in the past or to come, by the blocks known now.</summary>
    Task<IReadOnlySet<Guid>> FindBlockedAtAsync(
        IReadOnlyCollection<Guid> userIds, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>The SMS codes of this Baku day.</summary>
    Task<SmsStats> GetSmsStatsAsync(DateOnly day, CancellationToken cancellationToken);
}

/// <param name="Sent">Handed to the SMS sender, also those replaced by a newer code. Nobody knows whether they arrived.</param>
/// <param name="Confirmed">How many of these codes were entered correctly.</param>
public sealed record SmsStats(int Sent, int Confirmed);
