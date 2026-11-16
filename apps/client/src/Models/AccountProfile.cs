namespace AlbionPortaler.Client.Models;

// GET api/profile: the signed-in player and what they scanned.
public sealed class AccountProfile
{
    public ProfileUser User { get; init; } = new();
    public ProfileStats Stats { get; init; } = new();
    public IReadOnlyList<ProfileScan> RecentScans { get; init; } = Array.Empty<ProfileScan>();
}

public sealed class ProfileUser
{
    public string Username { get; init; } = "";
    public DateTime CreatedAt { get; init; }
}

public sealed class ProfileStats
{
    public int Total { get; init; }
    public int Walk { get; init; }
    public int Tooltip { get; init; }
    public int Minimap { get; init; }
    public int Maps { get; init; }
    public IReadOnlyList<string> Characters { get; init; } = Array.Empty<string>();
    public DateTime? LastScanAt { get; init; }
}

// Kind: "walk" (went through a portal), "tooltip" (read a portal tooltip) or "minimap" (counted its portals).
public sealed class ProfileScan
{
    public string Kind { get; init; } = "";
    public string MapId { get; init; } = "";
    public string? ToMapId { get; init; }
    public int? PortalCount { get; init; }
    public string? Character { get; init; }
    public DateTime ObservedAt { get; init; }
}
