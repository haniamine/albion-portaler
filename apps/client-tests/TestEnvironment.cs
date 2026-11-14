using System.Runtime.CompilerServices;

namespace AlbionPortaler.Client.Tests;

internal static class TestEnvironment
{
    // Keep settings and logs written by services under test out of the real app data folder.
    [ModuleInitializer]
    public static void Initialize()
    {
        Environment.SetEnvironmentVariable(
            "ALBION_PORTALER_CLIENT_DATA_DIR",
            Path.Combine(Path.GetTempPath(), "albion-portaler-client-tests"));
    }
}
