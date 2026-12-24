using System.Runtime.CompilerServices;

namespace IntegrationTests;

internal static class TestHostSettings
{
    /// <summary>
    /// Every host would watch appsettings*.json and user-secrets for changes, one inotify instance each. A run starts
    /// dozens of hosts and hits the per-user limit (128 on Fedora). Tests never change those files.
    /// </summary>
    [ModuleInitializer]
    internal static void DisableConfigReload() =>
        Environment.SetEnvironmentVariable("DOTNET_hostBuilder__reloadConfigOnChange", "false");
}
