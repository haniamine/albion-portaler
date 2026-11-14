using AlbionPortaler.Client.Models;
using AlbionPortaler.Client.Services.Albion;
using AlbionPortaler.Client.Services.Minimap;

namespace AlbionPortaler.Client.Services;

// Sends portal walk-throughs and the portals read from in-game tooltips to the
// web app, and keeps the portals of the current map fresh. Reports wait in
// memory while the web app is offline.
public sealed class PortalSyncService : IDisposable
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan AllMapsMaxAge = TimeSpan.FromMinutes(5);
    private const int MaxPendingReports = 100;

    private readonly SettingsService _settingsService;
    private readonly ApiClient _apiClient;
    private readonly ZoneCatalog _zoneCatalog;
    private readonly MapTracker _mapTracker;
    private readonly PortalScanner _portalScanner;
    private readonly LogService _logService;
    private readonly object _syncRoot = new();
    private readonly Queue<MapChangeReport> _pendingMapChanges = new();
    private readonly Queue<PortalScanReport> _pendingScans = new();
    private readonly Queue<MinimapScanReport> _pendingMinimapScans = new();
    // Portal counts of the current visit, and the count sent for it.
    private (string ZoneId, int? Network, int? Minimap, int? Sent)? _visitCount;
    private readonly SemaphoreSlim _wake = new(0, int.MaxValue);
    private CancellationTokenSource? _cancellationTokenSource;
    private Task? _loopTask;
    private IReadOnlyList<PortalConnection> _zoneConnections = Array.Empty<PortalConnection>();
    private IReadOnlyList<UnknownPortal> _zoneUnknownPortals = Array.Empty<UnknownPortal>();
    private Dictionary<string, MapContents> _zoneContents = new(StringComparer.Ordinal);
    private string? _connectionsZoneId;

    // Every known portal and "????", for looking around other maps in the graph.
    private IReadOnlyList<PortalConnection> _allConnections = Array.Empty<PortalConnection>();
    private IReadOnlyList<UnknownPortal> _allUnknownPortals = Array.Empty<UnknownPortal>();

    // Contents of every map, loaded when the player first looks at a far map.
    private Dictionary<string, MapContents> _allMaps = new(StringComparer.Ordinal);
    private DateTime _allMapsLoadedAt = DateTime.MinValue;
    private bool _loadingAllMaps;
    private PortalConnection? _lastUsedPortal;
    private TimeSpan _clockOffset;

    public PortalSyncService(
        SettingsService settingsService,
        ApiClient apiClient,
        ZoneCatalog zoneCatalog,
        MapTracker mapTracker,
        PortalScanner portalScanner,
        LogService logService)
    {
        _settingsService = settingsService;
        _apiClient = apiClient;
        _zoneCatalog = zoneCatalog;
        _mapTracker = mapTracker;
        _portalScanner = portalScanner;
        _logService = logService;
        _mapTracker.MapChanged += OnMapChanged;
        _portalScanner.PortalsDetected += OnPortalsDetected;
        _settingsService.SettingsChanged += (_, _) => Wake();
    }

    public event EventHandler? StateChanged;

    public bool? IsApiOnline { get; private set; }
    public string? LastApiError { get; private set; }

    // Server time estimate, so "time left" ignores a wrong local clock.
    public DateTime UtcNow => DateTime.UtcNow + _clockOffset;

    public int PendingReports
    {
        get
        {
            lock (_syncRoot)
            {
                return _pendingMapChanges.Count + _pendingScans.Count + _pendingMinimapScans.Count;
            }
        }
    }

    public IReadOnlyList<PortalConnection> CurrentZoneConnections
    {
        get
        {
            lock (_syncRoot)
            {
                return string.Equals(_connectionsZoneId, _mapTracker.CurrentZoneId, StringComparison.Ordinal)
                    ? _zoneConnections
                    : Array.Empty<PortalConnection>();
            }
        }
    }

    // Portals of the current map counted on its minimap but not identified yet.
    public IReadOnlyList<UnknownPortal> CurrentZoneUnknownPortals
    {
        get
        {
            lock (_syncRoot)
            {
                return string.Equals(_connectionsZoneId, _mapTracker.CurrentZoneId, StringComparison.Ordinal)
                    ? _zoneUnknownPortals
                    : Array.Empty<UnknownPortal>();
            }
        }
    }

    // Chests, gathering spots and dens of the current map or of a map it leads to,
    // once the web app sent them.
    public MapContents? ContentsOf(string zoneId)
    {
        lock (_syncRoot)
        {
            return string.Equals(_connectionsZoneId, _mapTracker.CurrentZoneId, StringComparison.Ordinal)
                ? _zoneContents.GetValueOrDefault(zoneId)
                : null;
        }
    }

    // Contents of any map: from the current map's data, else from the full list
    // (see LoadAllMapsAsync).
    public MapContents? ContentsAnywhere(string zoneId)
    {
        lock (_syncRoot)
        {
            var near = string.Equals(_connectionsZoneId, _mapTracker.CurrentZoneId, StringComparison.Ordinal)
                ? _zoneContents.GetValueOrDefault(zoneId)
                : null;
            return near ?? _allMaps.GetValueOrDefault(zoneId);
        }
    }

    // Open Roads portals of any map, soonest to close first; expired ones are left out.
    public IReadOnlyList<PortalConnection> PortalsOf(string zoneId)
    {
        var nowUtc = UtcNow;
        lock (_syncRoot)
        {
            return _allConnections
                .Where(connection => connection.IsPortal && connection.Touches(zoneId) && (connection.ExpiresAt is null || connection.ExpiresAt > nowUtc))
                .OrderBy(connection => connection.ExpiresAt ?? DateTime.MaxValue)
                .ToList();
        }
    }

    // Known open portals of a map, the "(N)" next to its name in the graph.
    public int KnownPortalCount(string zoneId) => PortalsOf(zoneId).Count;

    // Portals counted on a map's minimap whose destination is not known yet.
    public int UnknownPortalCount(string zoneId)
    {
        lock (_syncRoot)
        {
            return _allUnknownPortals.Count(portal => string.Equals(portal.ZoneId, zoneId, StringComparison.Ordinal));
        }
    }

    // Loads every map's contents (tier, quality, chests...) unless loaded recently.
    public async Task LoadAllMapsAsync()
    {
        lock (_syncRoot)
        {
            if (_loadingAllMaps || DateTime.UtcNow - _allMapsLoadedAt < AllMapsMaxAge)
            {
                return;
            }

            _loadingAllMaps = true;
        }

        try
        {
            var maps = await _apiClient.GetMapsAsync(_settingsService.Current);
            lock (_syncRoot)
            {
                _allMaps = maps.GroupBy(map => map.Id, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
                _allMapsLoadedAt = DateTime.UtcNow;
            }

            StateChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception exception)
        {
            // Retried after 30 s rather than on every click while the web app is down.
            lock (_syncRoot)
            {
                _allMapsLoadedAt = DateTime.UtcNow - AllMapsMaxAge + TimeSpan.FromSeconds(30);
            }

            _logService.Error("Could not load the maps' contents", exception);
        }
        finally
        {
            lock (_syncRoot)
            {
                _loadingAllMaps = false;
            }
        }
    }

    // The portal the player walked through most recently, offered for a quick size/time edit.
    public PortalConnection? LastUsedPortal
    {
        get
        {
            lock (_syncRoot)
            {
                return _lastUsedPortal;
            }
        }
    }

    public void Start()
    {
        if (_loopTask is not null)
        {
            return;
        }

        _cancellationTokenSource = new CancellationTokenSource();
        _loopTask = Task.Run(() => RunLoopAsync(_cancellationTokenSource.Token));
    }

    public void Wake()
    {
        _wake.Release();
    }

    public Task<IReadOnlyList<MapContents>> GetAllMapsAsync(CancellationToken cancellationToken = default)
    {
        return _apiClient.GetMapsAsync(_settingsService.Current, cancellationToken);
    }

    public async Task UpdatePortalAsync(string connectionId, int? size, bool clearSize, int? timeLeftMinutes)
    {
        var updated = await _apiClient.UpdateConnectionAsync(
            _settingsService.Current,
            connectionId,
            size,
            clearSize,
            timeLeftMinutes);

        lock (_syncRoot)
        {
            _zoneConnections = _zoneConnections.Select(connection => connection.Id == updated.Id ? updated : connection).ToList();
            _allConnections = _allConnections.Select(connection => connection.Id == updated.Id ? updated : connection).ToList();
            if (_lastUsedPortal?.Id == updated.Id)
            {
                _lastUsedPortal = updated;
            }
        }

        _logService.Information($"Updated portal {Describe(updated)}.");
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task DeletePortalAsync(string connectionId)
    {
        await _apiClient.DeleteConnectionAsync(_settingsService.Current, connectionId);

        lock (_syncRoot)
        {
            _zoneConnections = _zoneConnections.Where(connection => connection.Id != connectionId).ToList();
            _allConnections = _allConnections.Where(connection => connection.Id != connectionId).ToList();
            if (_lastUsedPortal?.Id == connectionId)
            {
                _lastUsedPortal = null;
            }
        }

        _logService.Information("Removed a portal from the map.");
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnMapChanged(object? sender, MapChange change)
    {
        var from = change.FromZoneId is null ? "?" : _zoneCatalog.DisplayName(change.FromZoneId);
        var to = _zoneCatalog.DisplayName(change.ToZoneId);

        if (change.IsWalkThrough && change.FromZoneId is not null && _zoneCatalog.IsRoadConnection(change.FromZoneId, change.ToZoneId))
        {
            var usedPortal = _portalScanner.TakeUsedPortal(change.FromZoneId, change.ToZoneId);
            Enqueue(_pendingMapChanges, new MapChangeReport
            {
                FromZoneId = change.FromZoneId,
                ToZoneId = change.ToZoneId,
                ObservedAt = change.ObservedAt,
                Character = SharedCharacterName(change.CharacterName),
                Size = usedPortal?.Size,
                SlotsLeft = usedPortal?.SlotsLeft,
                ExpiresAt = usedPortal?.ExpiresAt
            });

            _logService.Information($"Portal used: {from} → {to}.");
        }
        else if (change.IsWalkThrough && change.FromZoneId is not null && _zoneCatalog.IsStaticExit(change.FromZoneId, change.ToZoneId))
        {
            // Static exits show the route around the Roads on the web map.
            Enqueue(_pendingMapChanges, new MapChangeReport
            {
                FromZoneId = change.FromZoneId,
                ToZoneId = change.ToZoneId,
                ObservedAt = change.ObservedAt,
                Character = SharedCharacterName(change.CharacterName)
            });

            _logService.Information($"Exit walked: {from} → {to}.");
        }
        else
        {
            var how = change.IsWalkThrough ? "walked" : change.FromZoneId is null ? "located" : "teleported";
            _logService.Information($"Map change ({how}): {from} → {to}.");
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
        Wake();
    }

    private void OnPortalsDetected(object? sender, PortalScanResult result)
    {
        Enqueue(_pendingScans, new PortalScanReport
        {
            ZoneId = result.ZoneId,
            ObservedAt = result.ObservedAt,
            Character = SharedCharacterName(_mapTracker.CharacterName),
            Portals = result.Portals
                .Select(portal => new ScannedPortal
                {
                    ToZoneId = portal.DestinationZoneId,
                    Size = portal.Size,
                    SlotsLeft = portal.SlotsLeft,
                    ExpiresAt = portal.ExpiresAt
                })
                .ToList()
        });

        StateChanged?.Invoke(this, EventArgs.Empty);
        Wake();
    }

    // The portal objects counted in the traffic when joining a map (see PortalBurstCounter).
    // Roads maps send one more object than they have portals.
    public void ReportPortalBurst(PortalBurst burst)
    {
        if (!_settingsService.Current.CountPortalsFromNetwork || !_zoneCatalog.IsPortalZone(burst.ZoneId))
        {
            return;
        }

        var portals = _zoneCatalog.IsRoadZone(burst.ZoneId) ? burst.Messages - 1 : burst.Messages;
        if (portals <= 0)
        {
            return;
        }

        _logService.Information($"Network: {portals} portal(s) in {_zoneCatalog.DisplayName(burst.ZoneId)}.");
        ReportCount(burst.ZoneId, network: portals, minimap: null, burst.JoinedAt);
    }

    // The number of portal icons on a map's minimap (see MinimapScanner).
    public void ReportMinimapScan(MinimapScan scan)
    {
        ReportCount(scan.ZoneId, network: null, minimap: scan.PortalCount, scan.ObservedAt);
    }

    // Both counts can be off by one or two (an extra cyan mark on the minimap, an extra
    // encrypted object in the traffic), and an extra count shows as a "????" next to
    // portals already identified. So the lower count wins when both are known; a
    // missing "????" costs less than a false one, and hovering a portal still finds it.
    private void ReportCount(string zoneId, int? network, int? minimap, DateTime observedAt)
    {
        int count;
        lock (_syncRoot)
        {
            var visit = _visitCount is { } current && current.ZoneId == zoneId ? current : (zoneId, null, null, null);
            visit.Network = network ?? visit.Network;
            visit.Minimap = minimap ?? visit.Minimap;
            count = Math.Min(visit.Network ?? int.MaxValue, visit.Minimap ?? int.MaxValue);
            if (visit.Network is { } fromNetwork && visit.Minimap is { } fromMinimap && fromNetwork != fromMinimap)
            {
                _logService.Information($"Portal count in {_zoneCatalog.DisplayName(zoneId)}: network {fromNetwork}, minimap {fromMinimap}. Using {count}.");
            }

            var unchanged = visit.Sent == count;
            visit.Sent = count;
            _visitCount = visit;
            if (unchanged)
            {
                return;
            }
        }

        Enqueue(_pendingMinimapScans, PortalCountReport(zoneId, count, observedAt));
        StateChanged?.Invoke(this, EventArgs.Empty);
        Wake();
    }

    private MinimapScanReport PortalCountReport(string zoneId, int portals, DateTime observedAt)
    {
        return new MinimapScanReport
        {
            ZoneId = zoneId,
            ObservedAt = observedAt,
            Character = SharedCharacterName(_mapTracker.CharacterName),
            Portals = Enumerable.Range(0, portals).Select(_ => new MinimapPortalReport()).ToList()
        };
    }

    private async Task RunLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await SyncOnceAsync(cancellationToken);
                await _wake.WaitAsync(RefreshInterval, cancellationToken);

                // Several wake-ups while syncing only need one more pass.
                while (_wake.Wait(0))
                {
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                _logService.Error("Portal sync loop failed", exception);
            }
        }
    }

    private async Task SyncOnceAsync(CancellationToken cancellationToken)
    {
        var settings = _settingsService.Current;

        try
        {
            await FlushQueueAsync(_pendingMapChanges, report => SendMapChangeAsync(settings, report, cancellationToken), "map change report");
            await FlushQueueAsync(_pendingScans, scan => SendPortalScanAsync(settings, scan, cancellationToken), "portal scan");
            await FlushQueueAsync(_pendingMinimapScans, scan => SendMinimapScanAsync(settings, scan, cancellationToken), "minimap scan");

            var zoneId = _mapTracker.CurrentZoneId;
            if (zoneId is null)
            {
                var healthy = await _apiClient.CheckHealthAsync(settings, cancellationToken);
                SetApiState(healthy, healthy ? null : $"Web app unreachable at {settings.ApiBaseUrl}.");
                return;
            }

            var response = await _apiClient.GetConnectionsAsync(settings, zoneId, cancellationToken);
            lock (_syncRoot)
            {
                _zoneConnections = response.Connections;
                _zoneUnknownPortals = response.UnknownPortals;
                _zoneContents = response.Maps.ToDictionary(map => map.Id, StringComparer.Ordinal);
                _connectionsZoneId = zoneId;
                if (response.ServerTime != default)
                {
                    _clockOffset = response.ServerTime.ToUniversalTime() - DateTime.UtcNow;
                }
            }

            var all = await _apiClient.GetPortalsAsync(settings, cancellationToken);
            lock (_syncRoot)
            {
                _allConnections = all.Connections;
                _allUnknownPortals = all.UnknownPortals;
            }

            SetApiState(true, null);
        }
        catch (ApiClientException exception)
        {
            SetApiState(exception.StatusCode is not null and < 500, exception.Message);
        }
    }

    private async Task SendMapChangeAsync(ClientSettings settings, MapChangeReport report, CancellationToken cancellationToken)
    {
        var response = await _apiClient.ReportMapChangeAsync(settings, report, cancellationToken);
        if (response.Stored && response.Connection is { IsPortal: false } exit)
        {
            _logService.Information($"{(response.IsNew ? "Exit mapped" : "Exit confirmed")}: {Describe(exit)}.");
        }
        else if (response.Stored && response.Connection is not null)
        {
            lock (_syncRoot)
            {
                _lastUsedPortal = response.Connection;
            }

            var verb = response.IsNew ? "New portal mapped" : "Portal confirmed";
            _logService.Information($"{verb}: {Describe(response.Connection)}.");
        }
        else if (!response.Stored)
        {
            _logService.Information($"Web app skipped the map change: {response.Reason}");
        }
    }

    private async Task SendPortalScanAsync(ClientSettings settings, PortalScanReport scan, CancellationToken cancellationToken)
    {
        var response = await _apiClient.ReportPortalsAsync(settings, scan, cancellationToken);
        var skipped = response.Skipped > 0 ? $" ({response.Skipped} skipped)" : "";
        _logService.Information($"Sent {response.Stored} portal reading(s) for {_zoneCatalog.DisplayName(scan.ZoneId)}{skipped}.");
    }

    private async Task SendMinimapScanAsync(ClientSettings settings, MinimapScanReport scan, CancellationToken cancellationToken)
    {
        var response = await _apiClient.ReportMinimapScanAsync(settings, scan, cancellationToken);
        var unknown = response.UnknownPortals.Count;
        lock (_syncRoot)
        {
            if (string.Equals(_connectionsZoneId, scan.ZoneId, StringComparison.Ordinal))
            {
                _zoneUnknownPortals = response.UnknownPortals;
            }
        }

        _logService.Information(unknown == 0
            ? $"All {scan.Portals.Count} portal(s) of {_zoneCatalog.DisplayName(scan.ZoneId)} are identified."
            : $"{unknown} of {scan.Portals.Count} portal(s) of {_zoneCatalog.DisplayName(scan.ZoneId)} added as ????; hover them to identify them.");
    }

    // Sends queued items in order; a temporary failure keeps the rest for the next pass.
    private async Task FlushQueueAsync<T>(Queue<T> queue, Func<T, Task> send, string description)
    {
        while (true)
        {
            T item;
            lock (_syncRoot)
            {
                if (!queue.TryPeek(out item!))
                {
                    return;
                }
            }

            try
            {
                await send(item);
            }
            catch (ApiClientException exception) when (exception.IsPermanent)
            {
                _logService.Warning($"Dropped a {description}: {exception.Message}");
            }

            lock (_syncRoot)
            {
                queue.TryDequeue(out _);
            }
        }
    }

    private void Enqueue<T>(Queue<T> queue, T item)
    {
        lock (_syncRoot)
        {
            queue.Enqueue(item);
            while (queue.Count > MaxPendingReports)
            {
                queue.Dequeue();
            }
        }
    }

    private string? SharedCharacterName(string? characterName)
    {
        return _settingsService.Current.ShareCharacterName ? characterName : null;
    }

    private void SetApiState(bool online, string? error)
    {
        if (error is not null && error != LastApiError)
        {
            _logService.Warning(error);
        }
        else if (error is null && LastApiError is not null)
        {
            _logService.Information("Web app is reachable again.");
        }

        IsApiOnline = online;
        LastApiError = error;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private string Describe(PortalConnection connection)
    {
        return $"{_zoneCatalog.DisplayName(connection.ZoneA)} ⇄ {_zoneCatalog.DisplayName(connection.ZoneB)}";
    }

    public void Dispose()
    {
        _mapTracker.MapChanged -= OnMapChanged;
        _portalScanner.PortalsDetected -= OnPortalsDetected;
        _cancellationTokenSource?.Cancel();

        try
        {
            _loopTask?.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
            // Shutdown should not surface background cancellation noise.
        }

        _cancellationTokenSource?.Dispose();
        _wake.Dispose();
    }
}
