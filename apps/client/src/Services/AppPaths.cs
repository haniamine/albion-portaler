namespace AlbionPortaler.Client.Services;

public static class AppPaths
{
    public static string DataDirectory { get; } = ResolveDataDirectory();

    public static string SettingsPath => Path.Combine(DataDirectory, "settings.json");
    public static string LogPath => Path.Combine(DataDirectory, "albion-portaler-client.log");
    public static string MapHistoryPath => Path.Combine(DataDirectory, "map-history.json");
    public static string DebugDirectory => Path.Combine(DataDirectory, "debug");
    public static string RawPacketsPath => Path.Combine(DebugDirectory, "raw-packets.jsonl");
    public static string MapPacketsPath => Path.Combine(DebugDirectory, "map-packets.jsonl");
    public static string ZonesPath => Path.Combine(AppContext.BaseDirectory, "Data", "zones.json");

    public static void EnsureDataDirectory()
    {
        Directory.CreateDirectory(DataDirectory);
    }

    public static void EnsureDebugDirectory()
    {
        Directory.CreateDirectory(DebugDirectory);
    }

    private static string ResolveDataDirectory()
    {
        var overridePath = Environment.GetEnvironmentVariable("ALBION_PORTALER_CLIENT_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            return overridePath;
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Albion Portaler Client");
    }
}
