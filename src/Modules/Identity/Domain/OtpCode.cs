namespace Identity.Domain;

/// <summary>
/// One SMS code. Stored only as an HMAC (<see cref="CodeHash"/>). Open while <see cref="ClosedAt"/> is null; closed when
/// verified, replaced by a newer code or never (expired codes stay open and simply stop matching).
/// </summary>
internal sealed class OtpCode
{
    private OtpCode()
    {
    }

    public Guid Id { get; private set; }

    public string Phone { get; private set; } = null!;

    public byte[] CodeHash { get; private set; } = null!;

    public int Attempts { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public DateTimeOffset? VerifiedAt { get; private set; }

    public string? CreatedIp { get; private set; }

    public static OtpCode Issue(Guid id, string phone, byte[] codeHash, DateTimeOffset now, TimeSpan lifetime, string? ip) =>
        new() { Id = id, Phone = phone, CodeHash = codeHash, CreatedAt = now, ExpiresAt = now + lifetime, CreatedIp = ip };
}
