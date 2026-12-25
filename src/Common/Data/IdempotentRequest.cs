using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Common.Data;

/// <summary>
/// <c>{schema}.requests</c> of a module: one row per (user, RequestId), written in the same transaction as the change (rule 6).
/// </summary>
public sealed class IdempotentRequest
{
    public const string KeyConstraint = "pk_requests";

    private IdempotentRequest()
    {
    }

    public Guid UserId { get; private set; }

    public Guid RequestId { get; private set; }

    public byte[] PayloadHash { get; private set; } = [];

    public int StatusCode { get; private set; }

    public string? Response { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static IdempotentRequest Create(
        Guid userId, Guid requestId, byte[] payloadHash, int statusCode, string response, DateTimeOffset now) => new()
    {
        UserId = userId,
        RequestId = requestId,
        PayloadHash = payloadHash,
        StatusCode = statusCode,
        Response = response,
        CreatedAt = now,
    };
}

public sealed class IdempotentRequestConfiguration : IEntityTypeConfiguration<IdempotentRequest>
{
    public void Configure(EntityTypeBuilder<IdempotentRequest> builder)
    {
        builder.ToTable("requests");
        builder.HasKey(r => new { r.UserId, r.RequestId });
        builder.Property(r => r.Response).HasColumnType("jsonb");
    }
}
