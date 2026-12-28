using Common.Data;
using Matches.Domain;
using SharedKernel;

namespace Matches.Data;

internal static class MatchRequests
{
    /// <summary>Null for a new request.</summary>
    public static Task<Result<T>?> FindStoredAsync<T>(
        this MatchesDbContext db, Guid userId, Guid requestId, byte[] hash, CancellationToken cancellationToken) =>
        db.Requests.FindStoredAsync<T>(userId, requestId, hash, MatchesErrors.RequestIdReused, cancellationToken);

    public static void Store<T>(
        this MatchesDbContext db, Guid userId, Guid requestId, byte[] hash, int statusCode, T answer, DateTimeOffset now) =>
        db.Requests.Store(userId, requestId, hash, statusCode, answer, now);
}
