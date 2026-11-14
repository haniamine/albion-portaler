using AlbionPortaler.Client.Models;

namespace AlbionPortaler.Client.Services;

// Remembers where the player is and turns parser signals into map changes.
// Repeated signals for the current zone (Join after ChangeCluster, or the same
// packet seen on two adapters) are ignored.
public sealed class MapTracker
{
    public string? CurrentZoneId { get; private set; }
    public string? CharacterName { get; private set; }

    // The map the player walked in from (exit, gate or portal); null after a teleport,
    // respawn or login, since those do not come from a neighboring map.
    public string? CameFromZoneId => _lastChange is { IsWalkThrough: true } change ? change.FromZoneId : null;

    private MapChange? _lastChange;

    public event EventHandler<MapChange>? MapChanged;

    public void Apply(MapPacketSignal signal)
    {
        if (signal.CharacterName is not null)
        {
            CharacterName = signal.CharacterName;
        }

        if (string.Equals(signal.ZoneId, CurrentZoneId, StringComparison.Ordinal))
        {
            return;
        }

        var previousZoneId = CurrentZoneId;
        CurrentZoneId = signal.ZoneId;

        _lastChange = new MapChange(
            previousZoneId,
            signal.ZoneId,
            IsWalkThrough: signal.Kind == MapSignalKind.WalkedThrough && previousZoneId is not null,
            signal.ObservedAt,
            CharacterName);
        MapChanged?.Invoke(this, _lastChange);
    }
}
