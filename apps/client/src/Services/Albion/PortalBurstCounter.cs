using AlbionPortaler.Client.Models;

namespace AlbionPortaler.Client.Services.Albion;

// Encrypted 98- or 114-byte events sent in the 1.5 s after joining a map.
public sealed record PortalBurst(string ZoneId, int Messages, DateTime JoinedAt);

// Right after a Join the game server sends the map's Roads portal objects, each as
// one encrypted 98- or 114-byte event. Their contents cannot be read, but their
// number can. Checked on 2026-11-01 against the minimap on 7 visits of 5 maps:
// open-world maps get one per Roads portal; Roads maps get one per portal plus one
// more object (with or without a hideout, whatever the number of dungeons).
public sealed class PortalBurstCounter
{
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(1.5);
    private static readonly int[] PortalSizes = { 98, 114 };

    private readonly EncryptedEventReader _reader = new();
    private (string ZoneId, DateTime JoinedAt, int Messages)? _open;

    // Feeds one UDP payload with the map signals parsed from it; returns a burst once
    // its window has closed.
    public PortalBurst? Observe(byte[] payload, DateTime capturedAt, IReadOnlyList<MapPacketSignal> signals)
    {
        var portalEvents = _reader.Read(payload).Count(length => PortalSizes.Contains(length));
        PortalBurst? closed = null;

        if (_open is { } open && capturedAt - open.JoinedAt > Window)
        {
            closed = new PortalBurst(open.ZoneId, open.Messages, open.JoinedAt);
            _open = null;
        }

        if (signals.LastOrDefault(signal => signal.Kind == MapSignalKind.Joined) is { } joined)
        {
            _open = (joined.ZoneId, capturedAt, 0);
        }

        if (_open is { } current)
        {
            _open = current with { Messages = current.Messages + portalEvents };
        }

        return closed;
    }
}
