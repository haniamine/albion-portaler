namespace AlbionPortaler.Client.Models;

// One entry of Data/zones.json (see apps/web/scripts/build-zones.mjs).
public sealed class ZoneInfo
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Type { get; init; } = "";
    public string Color { get; init; } = "other";
    public int? Tier { get; init; }
    public string? Quality { get; init; }
    public bool Deep { get; init; }
    public string[] Exits { get; init; } = Array.Empty<string>();
}
