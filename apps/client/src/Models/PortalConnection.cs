namespace AlbionPortaler.Client.Models;

// Mirrors ConnectionDto in apps/web/lib/types.ts.
public sealed class PortalConnection
{
    public string Id { get; init; } = "";

    // "portal" (Roads portal) or "exit" (static exit walked between open-world zones).
    public string Kind { get; init; } = "portal";
    public bool IsPortal => Kind != "exit";
    public string ZoneA { get; init; } = "";
    public string ZoneB { get; init; } = "";
    public int? Size { get; init; }

    // Free slots when the in-game tooltip was read ("6" of 6/7).
    public int? SlotsLeft { get; init; }
    public DateTime? SlotsSeenAt { get; init; }

    // Null for exits, which stay until removed.
    public DateTime? ExpiresAt { get; init; }
    public bool ExpiresKnown { get; init; }
    public DateTime FirstSeenAt { get; init; }
    public DateTime LastSeenAt { get; init; }
    public int TimesSeen { get; init; }
    public string Source { get; init; } = "";
    public string? ReportedBy { get; init; }

    public string OtherEnd(string zoneId)
    {
        return string.Equals(ZoneA, zoneId, StringComparison.Ordinal) ? ZoneB : ZoneA;
    }

    public bool Touches(string zoneId)
    {
        return string.Equals(ZoneA, zoneId, StringComparison.Ordinal) ||
            string.Equals(ZoneB, zoneId, StringComparison.Ordinal);
    }
}

public sealed class ConnectionsResponse
{
    public List<PortalConnection> Connections { get; init; } = new();

    // Portals seen on the minimap whose destination is not known yet ("????").
    public List<UnknownPortal> UnknownPortals { get; init; } = new();

    // Chests, gathering spots and dens of the map and of the maps it leads to.
    public List<MapContents> Maps { get; init; } = new();
    public DateTime ServerTime { get; init; }
}

// Contents of a map from the web app's maps table (game data, albionmaps.com.br and
// player corrections). Keys as in apps/web/lib/zone-colors.ts.
public sealed class MapContents
{
    public string Id { get; init; } = "";

    // Name, color ("road", "black", …) and deep flag, as in data/zones.json.
    public string Name { get; init; } = "";
    public string Color { get; init; } = "other";
    public bool Deep { get; init; }

    // World type, e.g. OPENPVP_BLACK_3 (quality 3) or PASSAGE_BLACK (a tunnel, no quality).
    public string Type { get; init; } = "";

    // As stored on the web map (game data unless a player edited them).
    public int? Tier { get; init; }

    // Roads: "royal", "low", "medium", "high", "deep", "hideout"; black zones: "1" to "6".
    public string? Quality { get; init; }

    // "solo", "group", "elite" → count.
    public Dictionary<string, int>? Dens { get; init; }

    // "common", "rare", "smallGold", "largeGold" → count.
    public Dictionary<string, int>? Chests { get; init; }

    // Large gathering spots: "FIBER", "HIDE", "ORE", "ROCK", "WOOD" → count.
    public Dictionary<string, int>? Gathering { get; init; }
}

public sealed class MapChangeReport
{
    public string FromZoneId { get; init; } = "";
    public string ToZoneId { get; init; } = "";
    public DateTime ObservedAt { get; init; }
    public string? Character { get; init; }

    // Read from the tooltip of the portal walked through, when it was hovered.
    public int? Size { get; init; }
    public int? SlotsLeft { get; init; }
    public DateTime? ExpiresAt { get; init; }
}

// Portals of ZoneId read from their in-game tooltips.
public sealed class PortalScanReport
{
    public string ZoneId { get; init; } = "";
    public DateTime ObservedAt { get; init; }
    public string? Character { get; init; }
    public List<ScannedPortal> Portals { get; init; } = new();
}

public sealed class ScannedPortal
{
    public string ToZoneId { get; init; } = "";
    public int? Size { get; init; }
    public int? SlotsLeft { get; init; }
    public DateTime? ExpiresAt { get; init; }
}

// Portal icons counted on the minimap of ZoneId; destinations unknown.
public sealed class MinimapScanReport
{
    public string ZoneId { get; init; } = "";
    public DateTime ObservedAt { get; init; }
    public string? Character { get; init; }

    // One entry per icon. Size and position are left out: the icon does not show the size.
    public List<MinimapPortalReport> Portals { get; init; } = new();
}

public sealed class MinimapPortalReport
{
    public int? Size { get; init; }
}

public sealed class MinimapScanResponse
{
    public string ZoneId { get; init; } = "";

    // The icons not matched to a known portal of the map ("????" on the web map).
    public List<UnknownPortal> UnknownPortals { get; init; } = new();
}

public sealed class UnknownPortal
{
    public string Id { get; init; } = "";
    public string ZoneId { get; init; } = "";
    public int? Size { get; init; }
}

public sealed class PortalScanResponse
{
    public int Stored { get; init; }
    public int Skipped { get; init; }
    public List<PortalConnection> Connections { get; init; } = new();
}

public sealed class MapChangeResponse
{
    public bool Stored { get; init; }
    public string? Reason { get; init; }
    public bool IsNew { get; init; }
    public PortalConnection? Connection { get; init; }
}
