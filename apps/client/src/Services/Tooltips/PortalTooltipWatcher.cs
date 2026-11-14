namespace AlbionPortaler.Client.Services.Tooltips;

// Looks at the Albion window a few times per second while it is in front and hands
// every portal tooltip it can read to the PortalScanner. Only screen pixels are
// read; the game, its memory and its traffic are left alone.
public sealed class PortalTooltipWatcher : IDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(600);
    private const int CaptureWidth = 1400;
    private const int CaptureHeight = 1000;

    private readonly SettingsService _settingsService;
    private readonly ZoneCatalog _zoneCatalog;
    private readonly MapTracker _mapTracker;
    private readonly PortalScanner _portalScanner;
    private readonly LogService _logService;
    private CancellationTokenSource? _cancellationTokenSource;
    private Task? _loopTask;

    public PortalTooltipWatcher(
        SettingsService settingsService,
        ZoneCatalog zoneCatalog,
        MapTracker mapTracker,
        PortalScanner portalScanner,
        LogService logService)
    {
        _settingsService = settingsService;
        _zoneCatalog = zoneCatalog;
        _mapTracker = mapTracker;
        _portalScanner = portalScanner;
        _logService = logService;
    }

    public void Start()
    {
        if (_loopTask is not null)
        {
            return;
        }

        var reader = PortalTooltipReader.TryCreate(_zoneCatalog);
        if (reader is null)
        {
            _logService.Warning("Windows OCR is not available, so portal tooltips cannot be read. Add English in Windows language settings.");
            return;
        }

        _cancellationTokenSource = new CancellationTokenSource();
        _loopTask = Task.Run(() => RunAsync(reader, _cancellationTokenSource.Token));
    }

    private async Task RunAsync(PortalTooltipReader reader, CancellationToken cancellationToken)
    {
        var failures = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(Interval, cancellationToken);
                if (!_settingsService.Current.ReadPortalTooltips || _mapTracker.CurrentZoneId is not { } zoneId ||
                    ScreenCapture.CaptureAroundCursor(CaptureWidth, CaptureHeight) is not { } capture)
                {
                    continue;
                }

                if (await reader.ReadAsync(capture, zoneId) is { } tooltip)
                {
                    _portalScanner.Observe(tooltip, DateTime.UtcNow);
                }

                failures = 0;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                // Logged once per streak; a capture can fail while the game changes display mode.
                if (failures++ == 0)
                {
                    _logService.Error("Could not read the screen for portal tooltips", exception);
                }
            }
        }
    }

    public void Dispose()
    {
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
