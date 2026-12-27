using Common.Data;
using Community.Domain;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Community.Data;

/// <summary>
/// Everything that is written in the forum. Locks are taken in one order: the player, then the message. A player holds only their own
/// lock, an admin that of the author, so a ban and a new reply come one after another and the locks cannot form a cycle.
/// </summary>
internal sealed class ForumStore(CommunityDbContext db, TimeProvider clock)
{
    private static readonly TimeSpan Day = TimeSpan.FromHours(24);

    /// <summary>
    /// What one player does, one after another: the limits, the ban and a repeated request need no other protection. Saves and commits
    /// unless <paramref name="write"/> returned an error.
    /// </summary>
    public async Task<Result<T>> WriteAsync<T>(
        Guid playerId, Func<DateTimeOffset, Task<Result<T>>> write, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.LockPlayerAsync(playerId, cancellationToken);
        var result = await write(clock.GetUtcNow());
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return result;
    }

    /// <summary>A decision of an admin about one message. Never about their own.</summary>
    public async Task<Result> ModerateAsync(
        Guid messageId, Guid adminId, Func<Message, DateTimeOffset, Task<Result>> change, CancellationToken cancellationToken)
    {
        var found = await db.Messages.AsNoTracking()
            .Where(m => m.Id == messageId).Select(m => new { m.AuthorId }).SingleOrDefaultAsync(cancellationToken);
        if (found is null)
        {
            return CommunityErrors.MessageNotFound;
        }

        if (found.AuthorId == adminId)
        {
            return CommunityErrors.OwnCase;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (found.AuthorId is { } authorId)
        {
            await db.Database.LockPlayerAsync(authorId, cancellationToken);
        }

        var message = (await db.Messages.FromSql($"SELECT * FROM community.messages WHERE id = {messageId} FOR UPDATE")
            .ToListAsync(cancellationToken)).Single();
        var result = await change(message, clock.GetUtcNow());
        if (result.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return result;
    }

    /// <summary>Inside <see cref="WriteAsync"/>: nobody hides the message until the commit. Null when there is none.</summary>
    public async Task<Message?> KeepAsync(Guid messageId, CancellationToken cancellationToken) =>
        (await db.Messages.FromSql($"SELECT * FROM community.messages WHERE id = {messageId} FOR SHARE")
            .AsNoTracking().ToListAsync(cancellationToken)).SingleOrDefault();

    /// <summary>Null when there is no ban now.</summary>
    public Task<DateTimeOffset?> BannedUntilAsync(Guid? playerId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.WritingBans.AsNoTracking()
            .Where(b => b.PlayerId == playerId && b.Until > now)
            .Select(b => (DateTimeOffset?)b.Until)
            .SingleOrDefaultAsync(cancellationToken);

    /// <param name="written">The times of what the player has written so far.</param>
    public static async Task<Error?> CheckDayAsync(
        IQueryable<DateTimeOffset> written, int limit, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var since = now - Day;
        var last = await written.Where(at => at > since).OrderByDescending(at => at).Take(limit).ToListAsync(cancellationToken);
        return last.Count < limit ? null : CommunityErrors.DailyLimit(limit, last[^1] - since);
    }

    /// <summary>The line for the log, saved with the change.</summary>
    public void Log(
        Guid adminId, AdminActionType action, DateTimeOffset now, Guid? messageId, Guid? playerId, string? reason = null, string? details = null) =>
        db.AdminActions.Add(new AdminAction
        {
            Id = Guid.NewGuid(),
            AdminId = adminId,
            Action = action,
            MessageId = messageId,
            PlayerId = playerId,
            Reason = reason,
            Details = details,
            At = now,
        });
}
