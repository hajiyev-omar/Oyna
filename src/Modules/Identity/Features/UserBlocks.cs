using Identity.Contracts;
using Identity.Data;
using Identity.Domain;
using Microsoft.EntityFrameworkCore;
using Wolverine.EntityFrameworkCore;

namespace Identity.Features;

/// <summary>
/// What a block does, whoever asked for it: the sessions end and Matches hears about it. The caller holds the lock of the user,
/// commits, and then calls <see cref="FlushAsync"/>.
/// </summary>
internal sealed class UserBlocks(IdentityDbContext db, IDbContextOutbox<IdentityDbContext> outbox)
{
    /// <param name="noShows">Not null: the platform blocks for this many no-shows.</param>
    public async Task BlockAsync(
        User user,
        string reason,
        DateTimeOffset? until,
        bool removeFromMatches,
        DateTimeOffset now,
        CancellationToken cancellationToken,
        int? noShows = null)
    {
        user.Block(reason, until, now, noShows);
        await RevokeSessionsAsync(user.Id, now, cancellationToken);
        await outbox.PublishAsync(new UserBlockedV1(Guid.NewGuid(), now, user.SessionVersion, user.Id, until, removeFromMatches));
    }

    /// <summary>Ends the refresh tokens. The access tokens end with <see cref="User.SessionVersion"/>.</summary>
    public Task RevokeSessionsAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);

    public Task FlushAsync() => outbox.FlushOutgoingMessagesAsync();
}
