namespace AlbionPortaler.Client.Models;

public sealed class ClientSettings
{
    public string ApiBaseUrl { get; set; } = "http://localhost:3100";
    public string AccessKey { get; set; } = "";

    // The player's account on the web app (AccountService): the token from
    // POST /api/auth/client, sent instead of the access key. Empty when signed out.
    public string AccountToken { get; set; } = "";
    public string AccountUsername { get; set; } = "";

    public bool StartScannerOnLaunch { get; set; } = true;
    public bool ShareCharacterName { get; set; } = true;

    // Read portal tooltips (destination, slots, time to close) from the Albion window.
    public bool ReadPortalTooltips { get; set; } = true;

    // Count the portal icons on the minimap; the ones not identified yet show as "????".
    public bool ScanMinimapPortals { get; set; } = true;

    // Count the encrypted portal objects sent when joining a map (works with Albion in the background).
    public bool CountPortalsFromNetwork { get; set; } = true;
    public bool DebugPacketCaptureEnabled { get; set; }

    // The main window's sidebar shows icons only (Ctrl+B).
    public bool SidebarCollapsed { get; set; }

    // The main window's graph shows "(N)" after each map: its known open portals.
    public bool ShowKnownPortalCount { get; set; } = true;

    // The "Maps you can reach" graph drawn over the game (OverlayWindow).
    public OverlaySettings Overlay { get; set; } = new();

    // What the Route card looks for (RouteQuery turns it into a request to the web app).
    public RouteSettings Route { get; set; } = new();
}

public sealed class RouteSettings
{
    // "" (no route), "safe", "blue", "yellow", "red", "black", "road" or "name".
    public string Objective { get; set; } = "";

    // What counts as a safe zone: "blue", "yellow", "rest", "smuggler", "city".
    public List<string> SafeKinds { get; set; } = new() { "blue", "yellow", "rest", "smuggler", "city" };

    // Black zones and roads.
    public int? Tier { get; set; }
    public bool TierOrHigher { get; set; } = true;

    // Black zones "1" to "6", roads "royal", "low", "medium", "high", "deep", "hideout".
    public string? Quality { get; set; }

    // Black zones only: Q4 also finds Q5 and Q6.
    public bool QualityOrHigher { get; set; } = true;

    // Words of the map's name, as in the map search.
    public string Name { get; set; } = "";

    // Lists every match within MaxHops jumps instead of the three nearest.
    public bool Reach { get; set; }
    public int MaxHops { get; set; } = 4;

    // "shortest" or "safest" (as few red, black and Roads maps as possible).
    public string Prefer { get; set; } = "shortest";

    // 2, 7 or 20: portals known to be smaller are not used.
    public int PartySize { get; set; } = 2;
}

public sealed class OverlaySettings
{
    public const double MinSize = 220;

    public bool Enabled { get; set; }

    // Shows or hides the overlay from anywhere, Albion included (GlobalHotkey format).
    public string Hotkey { get; set; } = "Ctrl+Shift+O";
    public double Opacity { get; set; } = 0.9;
    public double BackgroundOpacity { get; set; } = 0.6;

    // Hidden while a window other than Albion or this client is in front.
    public bool OnlyOverAlbion { get; set; } = true;

    // Shown in screen captures, recordings and streams (OBS, Discord). Off by default:
    // screenshots then show the game without it.
    public bool VisibleInCaptures { get; set; }

    // Top-left corner in screen pixels; null places it on the right of the main screen.
    public int? X { get; set; }
    public int? Y { get; set; }
    public double Width { get; set; } = 440;
    public double Height { get; set; } = 400;

    // What the overlay leaves out: GraphDetailKind names ("Tier", "Quality", "Slots",
    // "TimeLeft") and MapContentsStrip icon names ("dungeon", "chest-rare", "wood"...).
    public List<string> Hidden { get; set; } = new();
}
