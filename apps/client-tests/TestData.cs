using AlbionPortaler.Client.Services;

namespace AlbionPortaler.Client.Tests;

internal static class TestData
{
    private static readonly Lazy<ZoneCatalog> LazyZones = new(() =>
        ZoneCatalog.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "zones.json"))));

    public static ZoneCatalog Zones => LazyZones.Value;
}
