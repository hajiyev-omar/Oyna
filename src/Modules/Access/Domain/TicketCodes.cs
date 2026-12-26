using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using OtpNet;

namespace Access.Domain;

/// <summary>
/// The changing code of a ticket (F34): TOTP of RFC 6238, counted by the phone without internet and by the server. The
/// secret is derived from a server key and the id of the ticket, so nothing in the database can make a code.
/// </summary>
internal sealed class TicketCodes(IOptions<AccessOptions> options)
{
    public const int Digits = 8;
    public const int PeriodSeconds = 15;

    private const string Prefix = "OYNA1.";
    private const int SecretBytes = 20;   // of RFC 4226 for SHA-1

    /// <summary>The code of the period before and after is good too: clocks differ, and a scan takes a moment.</summary>
    private static readonly VerificationWindow Drift = new(previous: 1, future: 1);

    private readonly Dictionary<int, byte[]> _keys =
        options.Value.TicketKeys.ToDictionary(k => k.Key, k => Convert.FromBase64String(k.Value));

    public short CurrentKeyId => (short)_keys.Keys.Max();

    public string SecretOf(Guid ticketId, short keyId) => Base32Encoding.ToString(Derive(ticketId, keyId)).TrimEnd('=');

    public string CodeAt(Guid ticketId, short keyId, DateTimeOffset at) => TotpOf(ticketId, keyId).ComputeTotp(at.UtcDateTime);

    public bool IsRight(Guid ticketId, short keyId, string code, DateTimeOffset at) =>
        IsCode(code) && TotpOf(ticketId, keyId).VerifyTotp(at.UtcDateTime, code, out _, Drift);

    public static bool IsCode(string text) => text.Length == Digits && text.All(char.IsAsciiDigit);

    /// <summary>The text of a QR, or 8 digits typed by hand: then nobody knows yet whose they are. Null for anything else.</summary>
    public static (Guid? TicketId, string Code)? Read(string text)
    {
        var clean = text.Replace(" ", string.Empty);
        if (IsCode(clean))
        {
            return (null, clean);
        }

        var parts = clean.Split('.');
        return parts.Length == 3 && clean.StartsWith(Prefix, StringComparison.Ordinal)
               && Guid.TryParse(parts[1], out var ticketId) && IsCode(parts[2])
            ? (ticketId, parts[2])
            : null;
    }

    private static Totp New(byte[] secret) => new(secret, PeriodSeconds, OtpHashMode.Sha1, Digits);

    private Totp TotpOf(Guid ticketId, short keyId) => New(Derive(ticketId, keyId));

    private byte[] Derive(Guid ticketId, short keyId) =>
        _keys.TryGetValue(keyId, out var key)
            ? HMACSHA256.HashData(key, ticketId.ToByteArray())[..SecretBytes]
            : throw new InvalidOperationException($"Access:TicketKeys:{keyId} was removed while tickets still use it.");
}
