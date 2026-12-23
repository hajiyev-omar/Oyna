using System.Security.Cryptography;

namespace IntegrationTests;

/// <summary>
/// Settings that real environments take from user-secrets or environment variables. The repo is public,
/// so tests generate the secrets per run and use fake numbers (+99450000xxxx).
/// </summary>
internal static class TestSecrets
{
    public const string AdminPhone = "+994500009999";
    public const string WebOrigin = "http://localhost:5173";

    public static IReadOnlyDictionary<string, string?> Settings { get; } = new Dictionary<string, string?>
    {
        ["Jwt:SigningKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)),
        ["Identity:CodePepper"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)),
        ["Identity:AdminPhones:0"] = AdminPhone,
        ["Cors:WebOrigins:0"] = WebOrigin,
    };

    private static int _next;

    /// <summary>A number no other test of this run uses: +99450000 and a 4-digit counter.</summary>
    public static string NewPhone() => $"+99450000{Interlocked.Increment(ref _next):D4}";
}
