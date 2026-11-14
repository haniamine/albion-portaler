using AlbionPortaler.Client.Models;
using AlbionPortaler.Client.Services.Tooltips;

namespace AlbionPortaler.Client.Services;

public sealed record DetectedPortal(string DestinationZoneId, int? Size, int? SlotsLeft, DateTime? ExpiresAt, DateTime ReadAt);

public sealed record PortalScanResult(string ZoneId, IReadOnlyList<DetectedPortal> Portals, DateTime ObservedAt);

// Collects the portals of the current map read from their in-game tooltips and
// reports new or changed readings as one batch. Readings of the map just left are
// kept, so the walk-through report can carry the timer and slots of the portal used.
// (Albion encrypts the portal objects in its network traffic, so tooltips are the source.)
public sealed class PortalScanner : IDisposable
{
    private static readonly TimeSpan BatchDelay = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan ResendAfter = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ExpiryTolerance = TimeSpan.FromMinutes(2);
    private const int KeptTimerReadings = 8;

    private readonly ZoneCatalog _zoneCatalog;
    private readonly MapTracker _mapTracker;
    private readonly LogService _logService;
    private readonly object _syncRoot = new();
    private readonly Dictionary<string, DetectedPortal> _portals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DetectedPortal> _reported = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<DateTime>> _timerReadings = new(StringComparer.Ordinal);
    private readonly Timer _batchTimer;
    private string? _zoneId;
    private (string ZoneId, Dictionary<string, DetectedPortal> Portals)? _previousZone;

    public PortalScanner(ZoneCatalog zoneCatalog, MapTracker mapTracker, LogService logService)
    {
        _zoneCatalog = zoneCatalog;
        _mapTracker = mapTracker;
        _logService = logService;
        _batchTimer = new Timer(_ => FlushBatch());
        _mapTracker.MapChanged += OnMapChanged;
    }

    public event EventHandler<PortalScanResult>? PortalsDetected;

    // Portals of the current map read from their tooltips.
    public IReadOnlyList<DetectedPortal> CurrentPortals
    {
        get
        {
            lock (_syncRoot)
            {
                return _zoneId == _mapTracker.CurrentZoneId ? _portals.Values.ToList() : Array.Empty<DetectedPortal>();
            }
        }
    }

    public void Observe(PortalTooltip tooltip, DateTime readAt)
    {
        var zoneId = _mapTracker.CurrentZoneId;
        if (zoneId is null || !_zoneCatalog.IsRoadConnection(zoneId, tooltip.DestinationZoneId))
        {
            return;
        }

        lock (_syncRoot)
        {
            if (_zoneId != zoneId)
            {
                ResetForZone(zoneId);
            }

            // A reading that missed a value keeps the one read before.
            _portals.TryGetValue(tooltip.DestinationZoneId, out var earlier);
            _portals[tooltip.DestinationZoneId] = new DetectedPortal(
                tooltip.DestinationZoneId,
                tooltip.Size ?? earlier?.Size,
                tooltip.SlotsLeft ?? earlier?.SlotsLeft,
                ConfirmedExpiry(tooltip.DestinationZoneId, tooltip.ClosesIn is { } closesIn ? readAt + closesIn : null) ?? earlier?.ExpiresAt,
                readAt);
        }

        _batchTimer.Change(BatchDelay, Timeout.InfiniteTimeSpan);
    }

    // A closing time counts once two readings agree on it (within ExpiryTolerance). The
    // OCR sometimes drops a part of the timer ("24m" for "1h 24m"), and a single reading
    // would then be stored as exact and close the portal an hour early. The tooltip is
    // read every 0.6 s while hovered, so a real timer is confirmed within a second.
    private DateTime? ConfirmedExpiry(string destinationZoneId, DateTime? expiresAt)
    {
        if (!_timerReadings.TryGetValue(destinationZoneId, out var readings))
        {
            readings = _timerReadings[destinationZoneId] = new List<DateTime>();
        }

        if (expiresAt is { } value)
        {
            readings.Add(value);
            if (readings.Count > KeptTimerReadings)
            {
                readings.RemoveAt(0);
            }
        }

        // The newest reading that an earlier one agrees with.
        for (var newest = readings.Count - 1; newest > 0; newest--)
        {
            for (var other = newest - 1; other >= 0; other--)
            {
                if ((readings[newest] - readings[other]).Duration() <= ExpiryTolerance)
                {
                    return readings[newest];
                }
            }
        }

        return null;
    }

    // The tooltip reading of the portal used to walk from `fromZoneId` to `toZoneId`, if any.
    public DetectedPortal? TakeUsedPortal(string fromZoneId, string toZoneId)
    {
        lock (_syncRoot)
        {
            if (_previousZone is { } previous && previous.ZoneId == fromZoneId && previous.Portals.TryGetValue(toZoneId, out var used))
            {
                _previousZone = null;
                return used;
            }

            return _zoneId == fromZoneId && _portals.TryGetValue(toZoneId, out var current) ? current : null;
        }
    }

    private void OnMapChanged(object? sender, MapChange change)
    {
        // Report what was read in the previous map before the player left it.
        _batchTimer.Change(Timeout.Infinite, Timeout.Infinite);
        FlushBatch();

        lock (_syncRoot)
        {
            _previousZone = _zoneId is null ? null : (_zoneId, new Dictionary<string, DetectedPortal>(_portals));
            ResetForZone(change.ToZoneId);
        }
    }

    private void ResetForZone(string zoneId)
    {
        _zoneId = zoneId;
        _portals.Clear();
        _reported.Clear();
        _timerReadings.Clear();
    }

    private void FlushBatch()
    {
        string? zoneId;
        List<DetectedPortal> fresh;

        lock (_syncRoot)
        {
            zoneId = _zoneId;
            fresh = _portals.Values
                .Where(portal => !_reported.TryGetValue(portal.DestinationZoneId, out var sent) || HasChanged(sent, portal))
                .ToList();
            foreach (var portal in fresh)
            {
                _reported[portal.DestinationZoneId] = portal;
            }
        }

        if (zoneId is null || fresh.Count == 0)
        {
            return;
        }

        var zoneName = _zoneCatalog.DisplayName(zoneId);
        foreach (var portal in fresh)
        {
            var slots = portal.SlotsLeft is { } left ? $"{left}/{portal.Size?.ToString() ?? "?"} slots" : "slots ?";
            var closes = portal.ExpiresAt is { } expiresAt ? $"closes {expiresAt.ToLocalTime():HH:mm}" : "timer ?";
            _logService.Information($"Portal read in {zoneName}: → {_zoneCatalog.DisplayName(portal.DestinationZoneId)} ({slots}, {closes}).");
        }

        PortalsDetected?.Invoke(this, new PortalScanResult(zoneId, fresh, DateTime.UtcNow));
    }

    private static bool HasChanged(DetectedPortal sent, DetectedPortal portal)
    {
        var expiryMoved = (sent.ExpiresAt, portal.ExpiresAt) switch
        {
            (null, null) => false,
            ({ } before, { } after) => (after - before).Duration() > ExpiryTolerance,
            _ => true
        };

        return sent.SlotsLeft != portal.SlotsLeft || sent.Size != portal.Size || expiryMoved || portal.ReadAt - sent.ReadAt > ResendAfter;
    }

    public void Dispose()
    {
        _mapTracker.MapChanged -= OnMapChanged;
        _batchTimer.Dispose();
    }
}
