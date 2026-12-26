using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SharedKernel;

namespace Common.Data;

/// <summary>Rule 6: the first answer of a <c>RequestId</c>, saved together with the change it made.</summary>
public static class RequestLog
{
    /// <summary>Null for a new request; <paramref name="reused"/> when the id came before with other data.</summary>
    public static async Task<Result<T>?> FindStoredAsync<T>(
        this DbSet<IdempotentRequest> requests, Guid userId, Guid requestId, byte[] hash, Error reused, CancellationToken cancellationToken)
    {
        var stored = await requests.AsNoTracking()
            .SingleOrDefaultAsync(r => r.UserId == userId && r.RequestId == requestId, cancellationToken);
        return stored is null ? null
            : stored.PayloadHash.AsSpan().SequenceEqual(hash) ? JsonSerializer.Deserialize<T>(stored.Response!)!
            : reused;
    }

    public static void Store<T>(
        this DbSet<IdempotentRequest> requests, Guid userId, Guid requestId, byte[] hash, int statusCode, T answer, DateTimeOffset now) =>
        requests.Add(IdempotentRequest.Create(userId, requestId, hash, statusCode, JsonSerializer.Serialize(answer), now));
}
