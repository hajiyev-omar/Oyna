namespace IntegrationTests;

/// <summary>
/// Settings that real environments take from user-secrets or environment variables. The repo is public,
/// so tests generate their own values per run.
/// </summary>
internal static class TestSecrets
{
    public static IReadOnlyDictionary<string, string?> Settings { get; } = new Dictionary<string, string?>();
}
