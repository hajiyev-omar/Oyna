using System.Text.Json;
using Common.Data;
using Matches.Domain;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Matches.Data;

/// <summary>Rule 6: the first answer of a <c>RequestId</c>, saved together with the change it made.</summary>
internal static class RequestLog
{
    /// <summary>Null for a new request.</summary>
    public static async Task<Result<T>?> FindStoredAsync<T>(
        this MatchesDbContext db, Guid userId, Guid requestId, byte[] hash, CancellationToken cancellationToken)
    {
        var stored = await db.Requests.AsNoTracking()
            .SingleOrDefaultAsync(r => r.UserId == userId && r.RequestId == requestId, cancellationToken);
        return stored is null ? null
            : stored.PayloadHash.AsSpan().SequenceEqual(hash) ? JsonSerializer.Deserialize<T>(stored.Response!)!
            : MatchesErrors.RequestIdReused;
    }

    public static void Store<T>(
        this MatchesDbContext db, Guid userId, Guid requestId, byte[] hash, int statusCode, T answer, DateTimeOffset now) =>
        db.Requests.Add(IdempotentRequest.Create(userId, requestId, hash, statusCode, JsonSerializer.Serialize(answer), now));
}
