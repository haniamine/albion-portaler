namespace AlbionPortaler.Client.Services;

// Which map the main window's graph is centered on when the player looks around
// (clicks a neighbor), with back / forward like a browser. Lasts for the session.
// The history holds map ids; a view equal to the player's map is the live view.
public sealed class MapBrowseHistory
{
    private const int MaxEntries = 100;
    private readonly List<string> _back = new();
    private readonly List<string> _forward = new();

    // The map looked at, or null when the graph follows the player.
    public string? BrowseZoneId { get; private set; }

    // The map centered just before this one (back, forward or a click), shown with its
    // own glow; cleared when the player changes map in game.
    public string? BrowsedFromZoneId { get; private set; }

    public bool CanGoBack => _back.Count > 0;
    public bool CanGoForward => _forward.Count > 0;

    public string? ViewZoneId(string? liveZoneId) => BrowseZoneId ?? liveZoneId;

    public void Navigate(string zoneId, string? liveZoneId)
    {
        var view = ViewZoneId(liveZoneId);
        if (string.Equals(view, zoneId, StringComparison.Ordinal))
        {
            return;
        }

        Push(_back, view);
        _forward.Clear();
        Show(zoneId, view, liveZoneId);
    }

    public void Back(string? liveZoneId) => Move(_back, _forward, liveZoneId);

    public void Forward(string? liveZoneId) => Move(_forward, _back, liveZoneId);

    // The player changed map in game: the graph follows them again, and back returns
    // to the map they were looking at.
    public void LiveMoved(string? liveZoneId)
    {
        if (BrowseZoneId is not null && !string.Equals(BrowseZoneId, liveZoneId, StringComparison.Ordinal))
        {
            Push(_back, BrowseZoneId);
        }

        BrowseZoneId = null;
        BrowsedFromZoneId = null;
    }

    private void Move(List<string> from, List<string> to, string? liveZoneId)
    {
        var view = ViewZoneId(liveZoneId);
        while (from.Count > 0)
        {
            var target = from[^1];
            from.RemoveAt(from.Count - 1);
            if (string.Equals(target, view, StringComparison.Ordinal))
            {
                continue;
            }

            Push(to, view);
            Show(target, view, liveZoneId);
            return;
        }
    }

    private void Show(string zoneId, string? fromZoneId, string? liveZoneId)
    {
        BrowseZoneId = string.Equals(zoneId, liveZoneId, StringComparison.Ordinal) ? null : zoneId;
        BrowsedFromZoneId = fromZoneId;
    }

    private static void Push(List<string> stack, string? zoneId)
    {
        if (zoneId is null || (stack.Count > 0 && stack[^1] == zoneId))
        {
            return;
        }

        stack.Add(zoneId);
        if (stack.Count > MaxEntries)
        {
            stack.RemoveAt(0);
        }
    }
}
