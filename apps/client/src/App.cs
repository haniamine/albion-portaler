using AlbionPortaler.Client.Services;
using AlbionPortaler.Client.Services.Minimap;
using AlbionPortaler.Client.Services.Tooltips;
using AlbionPortaler.Client.UI;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace AlbionPortaler.Client;

public sealed class App : Application
{
    private ApiClient? _apiClient;
    private AccountService? _accountService;
    private CaptureService? _captureService;
    private PortalScanner? _portalScanner;
    private PortalSyncService? _portalSyncService;
    private PortalTooltipWatcher? _tooltipWatcher;
    private MinimapScanner? _minimapScanner;
    private LogService? _logService;

    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme
        {
            Palettes = { [ThemeVariant.Dark] = new ColorPaletteResources { Accent = Color.Parse("#14B8A6") } }
        });
        foreach (var style in Palette.CreateStyles())
        {
            Styles.Add(style);
        }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            AppPaths.EnsureDataDirectory();

            _logService = new LogService();
            var settingsService = new SettingsService(_logService);
            Task.Run(settingsService.LoadAsync).GetAwaiter().GetResult();

            var zoneCatalog = ZoneCatalog.Load(_logService);
            var mapTracker = new MapTracker();
            var mapHistory = new MapHistoryService(mapTracker, _logService);
            _apiClient = new ApiClient();
            _accountService = new AccountService(settingsService, _apiClient, _logService);
            _accountService.Start();
            _portalScanner = new PortalScanner(zoneCatalog, mapTracker, _logService);
            _captureService = new CaptureService(settingsService, mapTracker, _logService);
            _portalSyncService = new PortalSyncService(settingsService, _apiClient, zoneCatalog, mapTracker, _portalScanner, _logService);
            _captureService.PortalBurstSeen += (_, burst) => _portalSyncService.ReportPortalBurst(burst);
            _portalSyncService.Start();
            var routeService = new RouteService(settingsService, _apiClient, _logService);
            _tooltipWatcher = new PortalTooltipWatcher(settingsService, zoneCatalog, mapTracker, _portalScanner, _logService);
            _tooltipWatcher.Start();
            _minimapScanner = new MinimapScanner(settingsService, zoneCatalog, mapTracker, _logService);
            _minimapScanner.Scanned += (_, scan) => _portalSyncService.ReportMinimapScan(scan);
            _minimapScanner.Start();

            // --replay <raw-packets.jsonl> plays a debug capture instead of listening to the network.
            var args = desktop.Args ?? Array.Empty<string>();
            var replayIndex = Array.IndexOf(args, "--replay");
            var replayPath = replayIndex >= 0 && replayIndex + 1 < args.Length ? args[replayIndex + 1] : null;

            desktop.MainWindow = new MainWindow(
                settingsService,
                zoneCatalog,
                mapTracker,
                mapHistory,
                _captureService,
                _portalScanner,
                _portalSyncService,
                routeService,
                _accountService,
                _logService,
                replayPath);

            desktop.Exit += (_, _) =>
            {
                _captureService?.Dispose();
                _tooltipWatcher?.Dispose();
                _minimapScanner?.Dispose();
                _portalSyncService?.Dispose();
                _portalScanner?.Dispose();
                _accountService?.Dispose();
                _apiClient?.Dispose();
                _logService?.Dispose();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
