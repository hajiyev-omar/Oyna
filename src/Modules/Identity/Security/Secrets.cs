using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Identity.Domain;
using Microsoft.Extensions.Options;

namespace Identity.Security;

/// <summary>Random codes and tokens, and the only way they are stored: as hashes.</summary>
internal sealed class Secrets(IOptions<IdentityOptions> options)
{
    private readonly byte[] _pepper = Encoding.UTF8.GetBytes(options.Value.CodePepper);

    public static string NewCode() =>
        RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);

    /// <summary>256 random bits, base64url.</summary>
    public static string NewRefreshToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    /// <summary>
    /// HMAC with a secret pepper, bound to the number. A plain hash of six digits falls to a million guesses
    /// offline; without the pepper a stolen table is useless.
    /// </summary>
    public byte[] HashCode(string phone, string code) =>
        HMACSHA256.HashData(_pepper, Encoding.UTF8.GetBytes($"{phone}:{code}"));

    public static byte[] HashRefreshToken(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    public bool CodeMatches(byte[] storedHash, string phone, string code) =>
        CryptographicOperations.FixedTimeEquals(storedHash, HashCode(phone, code));
}
