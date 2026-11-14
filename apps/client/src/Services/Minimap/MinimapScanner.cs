using AlbionPortaler.Client.Models;
using AlbionPortaler.Client.Services.Tooltips;

namespace AlbionPortaler.Client.Services.Minimap;

public sealed record MinimapScan(string ZoneId, int PortalCount, DateTime ObservedAt);

// Counts the portal icons on the minimap of the map the player is in, while the
// Albion window is in front. One count is reported per visit, once it reads the same a
// few times in a row; the web app turns the portals it cannot match yet into "????".
// Later readings are ignored: while the player moves, icons scroll out of the minimap
// and other cyan marks come into it, so the count drifts (4, 3, 5, 4… in one map) and
// each higher reading used to bring back a "????" for a portal already identified.
public sealed class MinimapScanner : IDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    // The minimap is drawn a moment after the loading screen.
    private static readonly TimeSpan SettleAfterMapChange = TimeSpan.FromSeconds(3);

    private const int ReadingsNeeded = 3;

    private readonly SettingsService _settingsService;
    private readonly ZoneCatalog _zoneCatalog;
    private readonly MapTracker _mapTracker;
    private readonly LogService _logService;
    private readonly object _syncRoot = new();
    private CancellationTokenSource? _cancellationTokenSource;
    private Task? _loopTask;
    private string? _zoneId;
    private DateTime _enteredAt;
    private int? _lastCount;
    private int _sameReadings;
    private int? _reportedCount;

    public MinimapScanner(SettingsService settingsService, ZoneCatalog zoneCatalog, MapTracker mapTracker, LogService logService)
    {
        _settingsService = settingsService;
        _zoneCatalog = zoneCatalog;
        _mapTracker = mapTracker;
        _logService = logService;
        _mapTracker.MapChanged += OnMapChanged;
    }

    public event EventHandler<MinimapScan>? Scanned;

    public void Start()
    {
        if (_loopTask is not null)
        {
            return;
        }

        _cancellationTokenSource = new CancellationTokenSource();
        _loopTask = Task.Run(() => RunAsync(_cancellationTokenSource.Token));
    }

    private void OnMapChanged(object? sender, MapChange change)
    {
        lock (_syncRoot)
        {
            _zoneId = change.ToZoneId;
            _enteredAt = DateTime.UtcNow;
            _lastCount = null;
            _sameReadings = 0;
            _reportedCount = null;
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        var failures = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(Interval, cancellationToken);
                if (!_settingsService.Current.ScanMinimapPortals || _mapTracker.CurrentZoneId is not { } zoneId ||
                    !_zoneCatalog.IsPortalZone(zoneId) ||
                    ScreenCapture.CaptureBottomRight(MinimapPortalDetector.RegionLeft, MinimapPortalDetector.RegionTop) is not { } capture)
                {
                    continue;
                }

                var count = MinimapPortalDetector.Detect(capture.Image, capture.WindowHeight / 1080.0).Count;
                if (Observe(zoneId, count, DateTime.UtcNow) is { } scan)
                {
                    _logService.Information($"Minimap of {_zoneCatalog.DisplayName(zoneId)}: {scan.PortalCount} portal(s).");
                    Scanned?.Invoke(this, scan);
                }

                failures = 0;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                if (failures++ == 0)
                {
                    _logService.Error("Could not read the minimap", exception);
                }
            }
        }
    }

    // Returns the scan to report once the count for the current map has settled; at most
    // one per visit.
    public MinimapScan? Observe(string zoneId, int count, DateTime readAt)
    {
        lock (_syncRoot)
        {
            if (_zoneId != zoneId)
            {
                // Started inside a map: no map change seen yet.
                _zoneId = zoneId;
                _enteredAt = DateTime.MinValue;
                _lastCount = null;
                _sameReadings = 0;
                _reportedCount = null;
            }

            if (_reportedCount is not null || readAt - _enteredAt < SettleAfterMapChange)
            {
                return null;
            }

            _sameReadings = count == _lastCount ? _sameReadings + 1 : 1;
            _lastCount = count;

            // No icon at all usually means the minimap is hidden or still loading.
            if (count == 0 || _sameReadings < ReadingsNeeded)
            {
                return null;
            }

            _reportedCount = count;
            return new MinimapScan(zoneId, count, readAt);
        }
    }

    public void Dispose()
    {
        _mapTracker.MapChanged -= OnMapChanged;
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
    }
}
