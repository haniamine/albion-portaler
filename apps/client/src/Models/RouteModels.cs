namespace AlbionPortaler.Client.Models;

// GET /api/route. Mirrors RouteResponse in apps/web/lib/route.ts.
public sealed class RouteResponse
{
    public string From { get; init; } = "";

    // To the nearest maps that match the objective, nearest first.
    public List<MapRoute> Routes { get; init; } = new();
    public DateTime ServerTime { get; init; }
}

public sealed class MapRoute
{
    public string TargetId { get; init; } = "";

    // From the start to the target, both included.
    public List<RouteStep> Steps { get; init; } = new();
    public int Hops { get; init; }

    // Red, black and Roads maps entered on the way (the target counts).
    public int Dangerous { get; init; }

    // When the first portal of the route closes; null when it uses static exits only.
    public DateTime? ExpiresAt { get; init; }

    // False when a portal's closing time is still the 24h estimate.
    public bool ExpiresKnown { get; init; }

    // Uses a portal whose size nobody set: it may be too small for the party.
    public bool UnknownSize { get; init; }

    // The map to walk into next; null once at the target.
    public string? NextZoneId => Steps.Count > 1 ? Steps[1].ZoneId : null;
}

public sealed class RouteStep
{
    public string ZoneId { get; init; } = "";

    // How the map is reached from the step before (none for the start).
    public RouteVia? Via { get; init; }
}

public sealed class RouteVia
{
    public string ConnectionId { get; init; } = "";

    // "portal" or "exit".
    public string Kind { get; init; } = "portal";
    public bool IsPortal => Kind != "exit";
    public int? Size { get; init; }
    public DateTime? ExpiresAt { get; init; }
    public bool ExpiresKnown { get; init; }
}
