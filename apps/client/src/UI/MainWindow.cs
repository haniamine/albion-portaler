using System.Diagnostics;
using AlbionPortaler.Client.Models;
using AlbionPortaler.Client.Services;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using static AlbionPortaler.Client.UI.Palette;

namespace AlbionPortaler.Client.UI;

public sealed class MainWindow : Window
{
    private const int MaxGraphNeighbors = 16;
    private static readonly IBrush StaticExitBrush = Brush.Parse("#334155");
    private static readonly IBrush UnknownFill = Brush.Parse("#1E293B");
    private static readonly int?[] PortalSizes = { 2, 7, 20, null };

    private readonly SettingsService _settingsService;
    private readonly ZoneCatalog _zoneCatalog;
    private readonly MapTracker _mapTracker;
    private readonly MapHistoryService _mapHistory;
    private readonly CaptureService _captureService;
    private readonly PortalScanner _portalScanner;
    private readonly PortalSyncService _portalSync;
    private readonly RouteService _routeService;
    private readonly LogService _logService;
    private readonly string? _replayPath;
    private readonly DispatcherTimer _refreshTimer;
    private const double SidebarWidth = 228;
    private const double SidebarCollapsedWidth = 68;
    private const double TitleBarHeight = 60;

    private readonly ContentControl _pageHost = new();
    private readonly List<Control> _sidebarLabels = new();
    private readonly Button _navMapButton;
    private readonly Button _navSearchButton;
    private readonly Button _navHistoryButton;
    private readonly Button _navLogsButton;
    private readonly Button _navSettingsButton;
    private readonly Button _navProfileButton;
    private readonly Button _collapseButton = new();
    private readonly Border _sidebar = new();
    private readonly TextBlock _pageTitleText = new()
    {
        FontSize = 20,
        FontWeight = FontWeight.SemiBold,
        Foreground = TextBrush,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly Ellipse _titleZoneDot = new() { Width = 9, Height = 9, StrokeThickness = 1.5, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _titleZoneText = new() { Foreground = MutedBrush, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Border _titleZoneChip = new();
    private Button? _activeNavButton;
    private readonly MapSearchModal _mapSearch;
    private Control? _mapPage;
    private Control? _historyPage;
    private Control? _settingsPage;
    private ProfilePage? _profilePage;
    private Control? _logsPage;
    private readonly StackPanel _historyRows = new() { Spacing = 1 };
    private readonly TextBlock _historyEmptyText = MutedText();

    // Sidebar footer: the Map Scanner and the web app connection.
    private readonly Ellipse _scannerDot = new() { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _scannerTitleText = new() { Foreground = TextBrush, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _scannerToggleButton = new() { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
    private static readonly Geometry PlayGeometry = Geometry.Parse(Icons.Play);
    private static readonly Geometry StopGeometry = Geometry.Parse(Icons.Stop);
    private readonly PathIcon _scannerCompactIcon = new() { Width = 16, Height = 16 };
    private readonly Ellipse _scannerCompactDot = new()
    {
        Width = 7,
        Height = 7,
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(0, -3, -6, 0)
    };
    private readonly Button _scannerCompactButton = new();
    private readonly Border _scannerCard = new();
    private readonly Ellipse _webDot = new() { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _webText = new() { Foreground = MutedBrush, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Control _webRow;

    private readonly Ellipse _zoneDot = new() { Width = 14, Height = 14, StrokeThickness = 2 };
    private readonly TextBlock _zoneNameText = new()
    {
        FontSize = 22,
        FontWeight = FontWeight.SemiBold,
        Foreground = TextBrush,
        TextWrapping = TextWrapping.Wrap
    };
    private readonly MapContentsStrip _zoneContentsStrip = new() { Margin = new Thickness(10, 4, 0, 0) };
    private readonly TextBlock _zoneDetailText = MutedText();
    private readonly TextBlock _characterText = MutedText();

    private readonly StackPanel _portalRows = new() { Spacing = 2 };
    private readonly TextBlock _portalsSummaryText = MutedText();
    private string _portalRowsSignature = "";

    private readonly Border _editorCard = new();
    private readonly TextBlock _editorHeadingText = SectionLabel("");
    private readonly TextBlock _editorTitleText = new()
    {
        FontSize = 15,
        FontWeight = FontWeight.SemiBold,
        Foreground = TextBrush,
        TextWrapping = TextWrapping.Wrap
    };
    private readonly TextBlock _editorDetailText = MutedText();
    private readonly Button[] _sizeButtons = PortalSizes.Select(size => new Button
    {
        Content = PortalFormat.SizeLabel(size),
        HorizontalAlignment = HorizontalAlignment.Stretch,
        HorizontalContentAlignment = HorizontalAlignment.Center
    }).ToArray();
    private readonly TextBox _timeLeftTextBox = new() { Watermark = "Time left, e.g. 3:12" };
    private readonly Button _savePortalButton = new() { Content = "Save" };
    private readonly Button _removePortalButton = new() { Content = "Remove" };
    private readonly TextBlock _editorStatusText = MutedText();
    private string? _editorConnectionId;
    private string? _selectedConnectionId;
    private int? _editorSize;
    private bool _editorSizeTouched;
    private bool _confirmRemove;

    private readonly RouteCard _routeCard;
    private readonly ZoneGraphView _graphView = new();
    private readonly MapBrowseHistory _browse = new();
    private readonly TextBlock _graphTitleText = SectionLabel("Maps you can reach");
    private readonly Button _backButton = GraphNavButton(Icons.Back, "Back (Alt+Left, mouse back button)");
    private readonly Button _forwardButton = GraphNavButton(Icons.Forward, "Forward (Alt+Right, mouse forward button)");
    private readonly Button _hereButton = GraphNavButton(Icons.MyMap, "Back to the map you are in", "My map");
    private readonly OverlayController _overlay;

    private readonly TextBlock _scannerStatusText = new() { Foreground = MutedBrush, FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxLines = 3, TextTrimming = TextTrimming.CharacterEllipsis };
    private string? _scannerMessage;

    private readonly AccountService _accountService;
    private readonly TextBox _accountUsernameTextBox = new() { Watermark = "Username" };
    private readonly TextBox _accountPasswordTextBox = new() { PasswordChar = '*', Watermark = "Password" };
    private readonly Button _signInButton = new() { Content = "Sign in" };
    private readonly Button _createAccountButton = new() { Content = "Create an account" };
    private readonly TextBlock _accountStatusText = new() { TextWrapping = TextWrapping.Wrap, FontSize = 13 };
    private readonly TextBox _signInServerTextBox = new() { Watermark = "e.g. http://localhost:3100" };
    private readonly TextBlock _signInServerText = new()
    {
        Foreground = MutedBrush,
        FontSize = 12,
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis
    };
    private readonly Button _changeServerButton = new() { Content = "Change", FontSize = 12, Padding = new Thickness(8, 2) };
    private readonly StackPanel _signInServerPanel = new() { Spacing = 6, IsVisible = false };
    // The app is shown only to a signed-in player; otherwise the sign-in screen covers it.
    private Control _appContent = null!;
    private Control _signInScreen = null!;
    private bool? _signedIn;
    private bool _signingIn;
    private readonly TextBox _apiBaseUrlTextBox = new();
    private readonly TextBox _accessKeyTextBox = new() { PasswordChar = '*' };
    private readonly TextBlock _npcapStatusText = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _installNpcapButton = new() { Content = "Install Npcap" };
    private readonly TextBlock _npcapHint = MutedText(
        "Npcap is the free capture driver from the Nmap project that lets the Map Scanner see Albion's network traffic. " +
        "The button downloads the official installer from npcap.com and opens it: click Yes, I Agree, Install, then Finish.");
    private (string Text, IBrush Brush)? _npcapMessage;
    private bool _installingNpcap;
    private readonly CheckBox _startOnLaunchCheckBox = new() { Content = "Start the Map Scanner when the app opens" };
    private readonly CheckBox _shareCharacterCheckBox = new() { Content = "Show my character name on the portals I map" };
    private readonly CheckBox _readTooltipsCheckBox = new() { Content = "Read portal tooltips (destination, slots, time to close) from the Albion window" };
    private readonly CheckBox _scanMinimapCheckBox = new() { Content = "Count portals on the minimap (unidentified ones show as ???? until hovered)" };
    private readonly CheckBox _countNetworkPortalsCheckBox = new() { Content = "Count portals from the network when joining a map (the minimap count wins when both exist)" };
    private readonly CheckBox _debugCaptureCheckBox = new() { Content = "Write map packets to debug files" };
    private readonly Button _saveSettingsButton = new() { Content = "Save settings" };
    private readonly TextBlock _settingsStatusText = MutedText();

    private readonly TextBox _logsTextBox = new()
    {
        IsReadOnly = true,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.NoWrap,
        FontFamily = new FontFamily("Consolas"),
        Background = Brush.Parse("#0B1424"),
        Foreground = Brush.Parse("#E2E8F0")
    };

    public MainWindow(
        SettingsService settingsService,
        ZoneCatalog zoneCatalog,
        MapTracker mapTracker,
        MapHistoryService mapHistory,
        CaptureService captureService,
        PortalScanner portalScanner,
        PortalSyncService portalSync,
        RouteService routeService,
        AccountService accountService,
        LogService logService,
        string? replayPath = null)
    {
        _accountService = accountService;
        _settingsService = settingsService;
        _zoneCatalog = zoneCatalog;
        _mapTracker = mapTracker;
        _mapHistory = mapHistory;
        _captureService = captureService;
        _portalScanner = portalScanner;
        _portalSync = portalSync;
        _routeService = routeService;
        _logService = logService;
        _replayPath = replayPath;
        _routeCard = new RouteCard(_settingsService, _routeService, _zoneCatalog, _portalSync);

        Title = "Albion Portaler Client";
        Icon = new WindowIcon(System.IO.Path.Combine(AppContext.BaseDirectory, "AppIcon.ico"));
        Width = 1120;
        Height = 760;
        MinWidth = 900;
        MinHeight = 620;
        Background = BackgroundBrush;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;

        foreach (var button in new[] { _savePortalButton, _saveSettingsButton })
        {
            button.Classes.Add("primary");
        }

        foreach (var button in _sizeButtons.Append(_removePortalButton))
        {
            button.Classes.Add("secondary");
        }

        _navMapButton = SidebarButton("Map", Icons.Map, "Ctrl+1");
        _navSearchButton = SidebarButton("Search maps", Icons.Search, "Ctrl+K");
        _navHistoryButton = SidebarButton("History", Icons.History, "Ctrl+2");
        _navLogsButton = SidebarButton("Logs", Icons.Logs, "Ctrl+3");
        _navSettingsButton = SidebarButton("Settings", Icons.Settings, "Ctrl+,");
        _navProfileButton = SidebarButton("Profile", Icons.Profile, "Ctrl+4");
        _webRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(4, 0),
            Background = Brushes.Transparent,
            Children = { _webDot, _webText }
        };

        _overlay = new OverlayController(_settingsService, _logService, this);
        _overlay.MapOptionsChanged += (_, _) => ApplyGraphOptions();
        ApplyGraphOptions();
        _mapSearch = new MapSearchModal(_portalSync.GetAllMapsAsync, OfflineMaps);
        _appContent = BuildContent();
        _signInScreen = BuildSignInScreen();
        Content = new Grid { Children = { _appContent, _signInScreen, _mapSearch } };
        LoadSettingsIntoForm();
        RefreshAccount();
        RefreshLogs();

        _navMapButton.Click += (_, _) => ShowMapPage();
        _navHistoryButton.Click += (_, _) => ShowHistoryPage();
        _navSettingsButton.Click += (_, _) => ShowSettingsPage();
        _navProfileButton.Click += (_, _) => ShowProfilePage();
        _navLogsButton.Click += (_, _) => ShowLogsPage();
        _navSearchButton.Click += (_, _) => _mapSearch.Open();
        _collapseButton.Click += async (_, _) => await SetSidebarCollapsedAsync(!_settingsService.Current.SidebarCollapsed);
        KeyDown += (_, e) =>
        {
            if (_signedIn != true)
            {
                return;
            }

            if (e.KeyModifiers == KeyModifiers.Alt && e.Key is Key.Left or Key.Right && _activeNavButton == _navMapButton)
            {
                Browse(e.Key == Key.Left ? (history, live) => history.Back(live) : (history, live) => history.Forward(live));
                e.Handled = true;
                return;
            }

            if (e.KeyModifiers != KeyModifiers.Control)
            {
                return;
            }

            Action? action = e.Key switch
            {
                Key.K => _mapSearch.Open,
                Key.D1 or Key.NumPad1 => ShowMapPage,
                Key.D2 or Key.NumPad2 => ShowHistoryPage,
                Key.D3 or Key.NumPad3 => ShowLogsPage,
                Key.D4 or Key.NumPad4 => ShowProfilePage,
                Key.OemComma => ShowSettingsPage,
                Key.B => () => _ = SetSidebarCollapsedAsync(!_settingsService.Current.SidebarCollapsed),
                _ => null
            };
            if (action is not null)
            {
                action();
                e.Handled = true;
            }
        };
        _scannerToggleButton.Click += async (_, _) => await ToggleCaptureAsync();
        _scannerCompactButton.Click += async (_, _) => await ToggleCaptureAsync();
        _savePortalButton.Click += async (_, _) => await SavePortalAsync();
        _removePortalButton.Click += async (_, _) => await RemovePortalAsync();
        _installNpcapButton.Click += async (_, _) => await InstallNpcapAsync();
        _saveSettingsButton.Click += async (_, _) => await SaveSettingsAsync();
        _signInButton.Click += async (_, _) => await SignInAsync();
        _accountPasswordTextBox.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                await SignInAsync();
            }
        };
        _createAccountButton.Click += (_, _) => OpenWebPage("signup", (_signInServerTextBox.Text ?? "").Trim());
        _changeServerButton.Click += (_, _) =>
        {
            _signInServerPanel.IsVisible = !_signInServerPanel.IsVisible;
            if (_signInServerPanel.IsVisible)
            {
                _signInServerTextBox.Focus();
            }
        };
        _signInServerTextBox.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                await SignInAsync();
            }
        };
        _accountService.Changed += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            RefreshAccount();
            RefreshStatus();
        });
        _graphView.MapClicked += (_, zoneId) => Browse((history, live) => history.Navigate(zoneId, live));
        _graphView.BackRequested += (_, _) => Browse((history, live) => history.Back(live));
        _graphView.ForwardRequested += (_, _) => Browse((history, live) => history.Forward(live));
        // A step of the route is shown in the graph like a clicked map.
        _routeCard.ZoneClicked += (_, zoneId) => Browse((history, live) => history.Navigate(zoneId, live));
        _routeCard.Changed += (_, _) => RefreshMap();
        _routeService.Changed += (_, _) => Dispatcher.UIThread.Post(RefreshMap);
        _backButton.Click += (_, _) => Browse((history, live) => history.Back(live));
        _forwardButton.Click += (_, _) => Browse((history, live) => history.Forward(live));
        _hereButton.Click += (_, _) => Browse((history, live) =>
        {
            if (live is not null)
            {
                history.Navigate(live, live);
            }
        });
        _timeLeftTextBox.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                await SavePortalAsync();
            }
        };

        for (var index = 0; index < _sizeButtons.Length; index++)
        {
            var size = PortalSizes[index];
            _sizeButtons[index].Click += (_, _) =>
            {
                _editorSize = size;
                _editorSizeTouched = true;
                UpdateSizeButtons();
            };
        }

        _logService.LogAdded += (_, entry) => Dispatcher.UIThread.Post(() => AppendLog(entry));
        _captureService.StatusChanged += (_, _) => Dispatcher.UIThread.Post(RefreshStatus);
        _portalSync.StateChanged += (_, _) => Dispatcher.UIThread.Post(RefreshAll);
        _mapTracker.MapChanged += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            _selectedConnectionId = null;
            _browse.LiveMoved(_mapTracker.CurrentZoneId);
            RefreshAll();
            RefreshHistory();
        });

        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _refreshTimer.Tick += (_, _) => RefreshAll();
        _refreshTimer.Start();

        Opened += async (_, _) =>
        {
            RefreshAll();
            if (_replayPath is not null)
            {
                await _captureService.ReplayAsync(_replayPath);
            }
            else if (_signedIn == true && _settingsService.Current.StartScannerOnLaunch && _captureService.IsNpcapInstalled())
            {
                await StartCaptureAsync();
            }
            else if (_signedIn != true)
            {
                _accountUsernameTextBox.Focus();
            }
        };
        Closed += (_, _) =>
        {
            _refreshTimer.Stop();
            _overlay.Dispose();
        };
    }

    private Control BuildContent()
    {
        var root = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        root.Children.Add(BuildSidebar());

        var windowButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                WindowButton(Icons.Minimize, "Minimize", () => WindowState = WindowState.Minimized),
                WindowButton(Icons.Maximize, "Maximize or restore", ToggleMaximize),
                WindowButton(Icons.Close, "Close", Close, isClose: true)
            }
        };

        _titleZoneChip.Background = SurfaceBrush;
        _titleZoneChip.BorderBrush = PanelBorderBrush;
        _titleZoneChip.BorderThickness = new Thickness(1);
        _titleZoneChip.CornerRadius = new CornerRadius(14);
        _titleZoneChip.Padding = new Thickness(10, 4, 12, 4);
        _titleZoneChip.Margin = new Thickness(16, 0, 0, 0);
        _titleZoneChip.VerticalAlignment = VerticalAlignment.Center;
        _titleZoneChip.Cursor = new Cursor(StandardCursorType.Hand);
        _titleZoneChip.Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _titleZoneDot, _titleZoneText } };
        ToolTip.SetTip(_titleZoneChip, "Where you are now · click to open the map");
        _titleZoneChip.PointerPressed += (_, e) =>
        {
            ShowMapPage();
            e.Handled = true;
        };

        var titleBar = new Border
        {
            Background = BackgroundBrush,
            Height = TitleBarHeight,
            Padding = new Thickness(24, 0, 12, 0),
            Child = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
                Children =
                {
                    WithColumn(_pageTitleText, 0),
                    WithColumn(_titleZoneChip, 1),
                    WithColumn(windowButtons, 2, new Thickness(12, 0, 0, 0))
                }
            }
        };
        _titleZoneChip.HorizontalAlignment = HorizontalAlignment.Left;
        MakeDragArea(titleBar);

        var main = new DockPanel { Children = { Docked(titleBar, Dock.Top), _pageHost } };
        root.Children.Add(WithColumn(main, 1));

        ShowMapPage();
        ApplySidebarCollapsed(_settingsService.Current.SidebarCollapsed);
        return root;
    }

    private Control BuildSidebar()
    {
        var brandText = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = "Albion Portaler", FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = TextBrush },
                new TextBlock { Text = $"v{AppVersion.Current}", FontSize = 11, Foreground = MutedBrush }
            }
        };
        _sidebarLabels.Add(brandText);

        var brand = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            Height = TitleBarHeight,
            Margin = new Thickness(10, 0, 0, 8),
            Children =
            {
                new Border
                {
                    Width = 30,
                    Height = 30,
                    CornerRadius = new CornerRadius(8),
                    Background = Brush.Parse("#12343A"),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new Ellipse { Width = 12, Height = 12, Fill = PrimaryBrush }
                },
                brandText
            }
        };

        var navLabel = SectionLabel("Navigate");
        navLabel.Margin = new Thickness(12, 0, 0, 6);
        _sidebarLabels.Add(navLabel);

        var nav = new StackPanel
        {
            Spacing = 2,
            Children = { navLabel, _navMapButton, _navSearchButton, _navHistoryButton, _navLogsButton }
        };

        // The Map Scanner card, or a single start/stop button when the sidebar is collapsed.
        _scannerToggleButton.Padding = new Thickness(10, 7);
        _scannerToggleButton.FontSize = 13;
        _scannerCard.Background = SurfaceBrush;
        _scannerCard.BorderBrush = PanelBorderBrush;
        _scannerCard.BorderThickness = new Thickness(1);
        _scannerCard.CornerRadius = new CornerRadius(8);
        _scannerCard.Padding = new Thickness(12);
        _scannerCard.Child = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _scannerDot, _scannerTitleText } },
                _scannerStatusText,
                _scannerToggleButton
            }
        };

        _scannerCompactButton.Content = new Grid { Children = { _scannerCompactIcon, _scannerCompactDot } };
        _scannerCompactButton.Classes.Add("side");
        _scannerCompactButton.HorizontalContentAlignment = HorizontalAlignment.Center;
        _scannerCompactButton.Padding = new Thickness(0, 10);

        var footer = new StackPanel
        {
            Spacing = 10,
            Children = { _navProfileButton, _navSettingsButton, _scannerCard, _scannerCompactButton, _webRow, _collapseButton }
        };

        _collapseButton.Classes.Add("side");
        _collapseButton.Padding = new Thickness(12, 8);

        var layout = new DockPanel
        {
            Children =
            {
                Docked(brand, Dock.Top),
                Docked(footer, Dock.Bottom),
                new ScrollViewer { Content = nav, Margin = new Thickness(0, 0, 0, 12) }
            }
        };

        _sidebar.Background = HeaderBrush;
        _sidebar.BorderBrush = PanelBorderBrush;
        _sidebar.BorderThickness = new Thickness(0, 0, 1, 0);
        _sidebar.Padding = new Thickness(12, 0, 12, 16);
        _sidebar.Child = layout;
        MakeDragArea(_sidebar);
        return _sidebar;
    }

    // Presses that no control handled (empty space, labels) move the borderless window.
    private void MakeDragArea(Control area)
    {
        area.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(area).Properties.IsLeftButtonPressed)
            {
                return;
            }

            if (e.ClickCount == 2)
            {
                ToggleMaximize();
            }
            else
            {
                BeginMoveDrag(e);
            }

            e.Handled = true;
        };
    }

    private void ShowMapPage() => SelectPage(_navMapButton, "Map", () => _mapPage ??= BuildMapPage());

    private void ShowHistoryPage() => SelectPage(_navHistoryButton, "Map history", () => _historyPage ??= BuildHistoryPage());

    private void ShowLogsPage() => SelectPage(_navLogsButton, "Logs", () => _logsPage ??= BuildLogsPage());

    private void ShowSettingsPage() => SelectPage(_navSettingsButton, "Settings", () => _settingsPage ??= BuildSettingsPage());

    private void ShowProfilePage()
    {
        var page = _profilePage ??= new ProfilePage(
            _accountService,
            _zoneCatalog,
            () => OpenWebPage($"u/{Uri.EscapeDataString(_accountService.Username ?? "")}"),
            SignOutAsync);
        SelectPage(_navProfileButton, "Profile", () => page);
        page.Refresh();
    }

    private void SelectPage(Button activeButton, string title, Func<Control> buildPage)
    {
        _pageHost.Content = buildPage();
        _pageTitleText.Text = title;
        _activeNavButton = activeButton;
        foreach (var button in new[] { _navMapButton, _navHistoryButton, _navSettingsButton, _navLogsButton, _navProfileButton })
        {
            button.Classes.Set("active", button == activeButton);
        }

        RefreshTitleZone();
    }

    private async Task SetSidebarCollapsedAsync(bool collapsed)
    {
        ApplySidebarCollapsed(collapsed);
        _settingsService.Current.SidebarCollapsed = collapsed;
        await _settingsService.SaveAsync(_settingsService.Current);
    }

    private void ApplySidebarCollapsed(bool collapsed)
    {
        _sidebar.Width = collapsed ? SidebarCollapsedWidth : SidebarWidth;
        foreach (var label in _sidebarLabels)
        {
            label.IsVisible = !collapsed;
        }

        _scannerCard.IsVisible = !collapsed;
        _scannerCompactButton.IsVisible = collapsed;
        _webText.IsVisible = !collapsed;
        _webRow.HorizontalAlignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Left;

        foreach (var button in new[] { _navMapButton, _navSearchButton, _navHistoryButton, _navLogsButton, _navProfileButton, _navSettingsButton, _collapseButton })
        {
            button.HorizontalContentAlignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        }

        _collapseButton.Content = SidebarButtonContent(
            collapsed ? "Expand" : "Collapse",
            collapsed ? Icons.Expand : Icons.Collapse,
            "Ctrl+B",
            trackLabels: false,
            showLabels: !collapsed);
        ToolTip.SetTip(_collapseButton, (collapsed ? "Expand the sidebar" : "Collapse the sidebar") + " (Ctrl+B)");
    }

    private void RefreshTitleZone()
    {
        var zoneId = _mapTracker.CurrentZoneId;
        // The map page already shows where you are, in large.
        _titleZoneChip.IsVisible = zoneId is not null && _activeNavButton != _navMapButton;
        if (zoneId is null)
        {
            return;
        }

        var zone = _zoneCatalog.Find(zoneId);
        var style = ZoneStyle(zone?.Color, zone?.Deep ?? false);
        _titleZoneDot.Fill = style.Fill;
        _titleZoneDot.Stroke = style.Border;
        _titleZoneText.Text = _zoneCatalog.DisplayName(zoneId) + (zone?.Tier is { } tier ? $" · T{tier}" : "");
    }

    private Control BuildMapPage()
    {
        var hereCard = Card(new StackPanel
        {
            Spacing = 6,
            Children =
            {
                SectionLabel("You are here"),
                new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("Auto,*"),
                    Children =
                    {
                        WithColumn(_zoneDot, 0, new Thickness(0, 9, 10, 0), VerticalAlignment.Top),
                        // The contents icons follow the name, or go under it when the name is long.
                        WithColumn(new WrapPanel { Children = { _zoneNameText, _zoneContentsStrip } }, 1)
                    }
                },
                _zoneDetailText,
                _characterText
            }
        });

        var sizeGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*") };
        for (var index = 0; index < _sizeButtons.Length; index++)
        {
            sizeGrid.Children.Add(WithColumn(_sizeButtons[index], index, new Thickness(index == 0 ? 0 : 6, 0, 0, 0)));
        }

        var editorActions = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"),
            Children =
            {
                WithColumn(_timeLeftTextBox, 0),
                WithColumn(_savePortalButton, 1, new Thickness(8, 0, 0, 0)),
                WithColumn(_removePortalButton, 2, new Thickness(8, 0, 0, 0))
            }
        };

        _editorCard.Child = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                _editorHeadingText,
                _editorTitleText,
                _editorDetailText,
                new TextBlock { Text = "Size, then the time shown when you hover the portal:", Foreground = MutedBrush, Margin = new Thickness(0, 4, 0, 0) },
                sizeGrid,
                editorActions,
                _editorStatusText
            }
        };
        StyleCard(_editorCard);
        _editorCard.IsVisible = false;

        var portalsCard = Card(new StackPanel
        {
            Spacing = 6,
            Children = { SectionLabel("Portals in this map"), _portalsSummaryText, _portalRows }
        });

        var cards = new StackPanel
        {
            Spacing = 12,
            Children = { hereCard, Card(_routeCard), _editorCard, portalsCard }
        };

        var legend = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var (label, brush) in new[] { ("2", SizeBrush(2)), ("7", SizeBrush(7)), ("20", SizeBrush(20)), ("unknown size", SizeBrush(null)) })
        {
            legend.Children.Add(LegendItem(new Border { Width = 16, Height = 3, Background = brush, CornerRadius = new CornerRadius(2) }, label));
        }
        legend.Children.Add(LegendItem(new Line
        {
            StartPoint = new Point(0, 1),
            EndPoint = new Point(16, 1),
            Stroke = MutedBrush,
            StrokeThickness = 2,
            StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 2, 1.5 }
        }, "dashed = estimated time or static exit"));
        legend.Children.Add(LegendItem(
            new Border { Width = 16, Height = 3, Background = ZoneGraphView.RouteBrush, CornerRadius = new CornerRadius(2) }, "route"));
        foreach (var (label, brush) in new[]
                 {
                     ("came from", ZoneGraphView.CameFromBrush),
                     ("looked at before", ZoneGraphView.BrowsedFromBrush),
                     ("you", ZoneGraphView.HereBrush)
                 })
        {
            legend.Children.Add(LegendItem(new Ellipse { Width = 10, Height = 10, Stroke = brush, StrokeThickness = 2 }, label));
        }

        var graphCard = new Border
        {
            Background = SurfaceBrush,
            BorderBrush = PanelBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(16),
            Child = new DockPanel
            {
                Children =
                {
                    Docked(new Grid
                    {
                        Children =
                        {
                            new StackPanel
                            {
                                Orientation = Orientation.Horizontal,
                                Spacing = 6,
                                VerticalAlignment = VerticalAlignment.Center,
                                Children = { _backButton, _forwardButton, WithAlignment(_graphTitleText, VerticalAlignment.Center), _hereButton }
                            },
                            _overlay.Buttons
                        }
                    }, Dock.Top),
                    Docked(legend, Dock.Bottom),
                    _graphView
                }
            }
        };

        return new MapPageLayout(cards, graphCard, PageMargin);
    }

    // Wide: the cards in a 380px column on the left, the graph filling the rest.
    // Narrow (the graph would be cramped): the graph first at full width, then the cards
    // one under the other, all in one scrolling column.
    private sealed class MapPageLayout : Border
    {
        private const double NarrowBelow = 1000;
        private const double MinNarrowGraphHeight = 380;

        private readonly Control _cards;
        private readonly Control _graphCard;
        private readonly Thickness _pageMargin;
        private readonly ScrollViewer _cardsScroller = new();
        private readonly Grid _wide = new() { ColumnDefinitions = new ColumnDefinitions("380,*") };
        private readonly StackPanel _narrowStack = new() { Spacing = 12 };
        private readonly ScrollViewer _narrow = new();
        private bool? _isNarrow;

        public MapPageLayout(Control cards, Control graphCard, Thickness pageMargin)
        {
            _cards = cards;
            _graphCard = graphCard;
            _pageMargin = pageMargin;
            _wide.Margin = pageMargin;
            _narrow.Content = new Border { Padding = pageMargin, Child = _narrowStack };
            Grid.SetColumn(_cardsScroller, 0);
            Grid.SetColumn(_graphCard, 1);
            Apply(narrow: false);
        }

        protected override void OnSizeChanged(SizeChangedEventArgs e)
        {
            base.OnSizeChanged(e);
            var narrow = e.NewSize.Width < NarrowBelow;
            if (narrow != _isNarrow)
            {
                Apply(narrow);
            }

            if (narrow)
            {
                // Most of the visible height, so the graph stays readable and the cards peek below.
                var visible = e.NewSize.Height - _pageMargin.Top - _pageMargin.Bottom;
                _graphCard.Height = Math.Max(MinNarrowGraphHeight, visible * 0.75);
            }
        }

        private void Apply(bool narrow)
        {
            _isNarrow = narrow;
            // A control has one parent: take both out of the other layout first.
            _wide.Children.Clear();
            _narrowStack.Children.Clear();
            _cardsScroller.Content = null;
            if (narrow)
            {
                _graphCard.Margin = new Thickness(0);
                _narrowStack.Children.Add(_graphCard);
                _narrowStack.Children.Add(_cards);
                Child = _narrow;
            }
            else
            {
                _graphCard.Height = double.NaN;
                _graphCard.Margin = new Thickness(16, 0, 0, 0);
                _cardsScroller.Content = _cards;
                _wide.Children.Add(_cardsScroller);
                _wide.Children.Add(_graphCard);
                Child = _wide;
            }
        }
    }

    // Pages sit under the title bar, which already gives them their top space.
    private static readonly Thickness PageMargin = new(24, 0, 24, 24);

    private Control BuildHistoryPage()
    {
        var heading = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("130,55,125,*,155,210"),
            Margin = new Thickness(14, 0, 14, 8)
        };
        var labels = new[] { "Time", "Tier", "Zone", "Name", "Type", "From" };
        for (var index = 0; index < labels.Length; index++)
        {
            heading.Children.Add(WithColumn(SectionLabel(labels[index]), index));
        }

        var content = new StackPanel { Spacing = 2, Children = { heading, _historyEmptyText, _historyRows } };
        RefreshHistory();
        return new ScrollViewer
        {
            Content = new Border { Padding = PageMargin, Child = content }
        };
    }

    private void RefreshHistory()
    {
        var entries = _mapHistory.Recent();
        _historyEmptyText.Text = entries.Count == 0
            ? "No map visits yet. Start the Map Scanner and change maps in Albion."
            : "";
        _historyRows.Children.Clear();
        for (var rowIndex = 0; rowIndex < entries.Count; rowIndex++)
        {
            var entry = entries[rowIndex];
            var zone = _zoneCatalog.Find(entry.ToZoneId);
            var style = ZoneStyle(zone?.Color, zone?.Deep ?? false);
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("130,55,125,*,155,210") };
            var values = new[]
            {
                entry.ObservedAt.ToLocalTime().ToString("g"),
                zone?.Tier is { } tier ? $"{tier}" : "—",
                style.Label,
                _zoneCatalog.DisplayName(entry.ToZoneId),
                entry.FromZoneId is null ? "Located" : entry.IsWalkThrough ? "Walked through" : "Teleported",
                entry.FromZoneId is null ? "—" : _zoneCatalog.DisplayName(entry.FromZoneId)
            };
            for (var index = 0; index < values.Length; index++)
            {
                row.Children.Add(WithColumn(new TextBlock
                {
                    Text = values[index],
                    Foreground = TextBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(index == 0 ? 0 : 8, 0, 8, 0)
                }, index));
            }

            var markedRow = new Grid { ColumnDefinitions = new ColumnDefinitions("3,*") };
            markedRow.Children.Add(new Border { Background = style.Border });
            markedRow.Children.Add(WithColumn(row, 1, new Thickness(10, 12, 10, 12)));
            _historyRows.Children.Add(new Border
            {
                Background = rowIndex % 2 == 0 ? SurfaceBrush : SubtleSurfaceBrush,
                BorderBrush = PanelBorderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Child = markedRow
            });
        }
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private static Button WindowButton(string iconData, string tooltip, Action onClick, bool isClose = false)
    {
        var button = new Button
        {
            Content = new PathIcon { Width = 11, Height = 11, Data = Geometry.Parse(iconData) },
            Width = 40,
            Height = 34,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(6),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        button.Classes.Add("nav");
        if (isClose)
        {
            button.Classes.Add("close");
        }

        button.Click += (_, _) => onClick();
        ToolTip.SetTip(button, tooltip);
        return button;
    }

    private Control BuildSettingsPage()
    {
        _installNpcapButton.Classes.Add("primary");
        var npcapRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Children = { WithColumn(_npcapStatusText, 0), WithColumn(_installNpcapButton, 1, new Thickness(8, 0, 0, 0)) }
        };

        var content = new StackPanel
        {
            Spacing = 14,
            MaxWidth = 760,
            HorizontalAlignment = HorizontalAlignment.Left,
            Children =
            {
                Card(new StackPanel
                {
                    Spacing = 10,
                    Children =
                    {
                        SectionLabel("Web app"),
                        FormField("Web app URL", _apiBaseUrlTextBox),
                        FormField("Access key", _accessKeyTextBox),
                        MutedText("Use the URL of your Albion Portaler web map. The access key is only needed when the web app sets PORTALER_ACCESS_KEY.")
                    }
                }),
                Card(new StackPanel
                {
                    Spacing = 10,
                    Children =
                    {
                        SectionLabel("Map Scanner"),
                        FormField("Npcap", npcapRow),
                        _npcapHint,
                        _startOnLaunchCheckBox,
                        _shareCharacterCheckBox,
                        _readTooltipsCheckBox,
                        _scanMinimapCheckBox,
                        _countNetworkPortalsCheckBox,
                        _debugCaptureCheckBox,
                        MutedText($"Debug files are written to {AppPaths.DebugDirectory}")
                    }
                }),
                Card(new StackPanel
                {
                    Spacing = 6,
                    Children =
                    {
                        SectionLabel("Privacy"),
                        MutedText("Albion Portaler captures local network traffic only to detect your map changes. " +
                            "While Albion is the window in front, it reads portal tooltips from the screen pixels around the mouse, " +
                            "like a screenshot; captures stay on this PC. " +
                            "It does not read game memory, modify the game, or automate anything. " +
                            "Only portal connections between Avalonian Roads zones are sent to the web app.")
                    }
                }),
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 12,
                    Children = { _saveSettingsButton, WithAlignment(_settingsStatusText, VerticalAlignment.Center) }
                }
            }
        };

        return new ScrollViewer { Content = new Border { Padding = PageMargin, Child = content } };
    }

    private Control BuildLogsPage()
    {
        var openFolderButton = new Button { Content = "Open data folder" };
        openFolderButton.Classes.Add("secondary");
        openFolderButton.Click += (_, _) => OpenDataFolder();

        var page = new DockPanel { Margin = PageMargin };
        page.Children.Add(Docked(new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(0, 0, 0, 12),
            Children =
            {
                WithColumn(MutedText($"Recent client events. Settings, history and full logs are in {AppPaths.DataDirectory}"), 0, new Thickness(0, 0, 12, 0), VerticalAlignment.Center),
                WithColumn(openFolderButton, 1)
            }
        }, Dock.Top));
        page.Children.Add(_logsTextBox);
        return page;
    }

    private void RefreshAll()
    {
        RefreshStatus();
        RefreshMap();
        RefreshTitleZone();
    }

    private void RefreshStatus()
    {
        var status = _captureService.GetStatus();
        var (scannerTitle, scannerBrush) = status switch
        {
            { IsNpcapInstalled: false } => ("Npcap missing", DangerBrush),
            { IsCapturing: true } => ("Scanning", SuccessBrush),
            _ when _scannerMessage is not null => ("Scanner error", DangerBrush),
            _ => ("Scanner stopped", MutedBrush)
        };
        _scannerDot.Fill = scannerBrush;
        _scannerTitleText.Text = scannerTitle;

        var pending = _portalSync.PendingReports;
        var queued = pending > 0 ? $" · {pending} queued" : "";
        var (webText, webBrush) = _portalSync.IsApiOnline switch
        {
            true when _portalSync.LastApiError is null => ($"Web online{queued}", SuccessBrush),
            true => ($"Web error{queued}", WarningBrush),
            false => ($"Web offline{queued}", DangerBrush),
            _ => ("Web: checking…", MutedBrush)
        };
        _webText.Text = webText;
        _webDot.Fill = webBrush;
        var account = _accountService.Username is { } username ? $"Signed in as {username}" : "Not signed in";
        ToolTip.SetTip(_webRow, $"{webText} · {account}\n{_portalSync.LastApiError ?? _settingsService.Current.ApiBaseUrl}");

        _scannerStatusText.Text = status.IsCapturing
            ? $"{status.AlbionPackets:N0} Albion packets · {status.AdapterLabel}"
            : _scannerMessage ?? _npcapMessage?.Text ?? (status.IsNpcapInstalled
                ? "Start it to follow your map changes."
                : "Install Npcap to follow your map changes.");
        _scannerStatusText.Foreground = status.IsCapturing ? MutedBrush
            : _scannerMessage is not null ? DangerBrush
            : _npcapMessage?.Brush ?? MutedBrush;
        ToolTip.SetTip(_scannerStatusText, _scannerStatusText.Text);

        // Without Npcap, the scanner button runs its setup.
        _npcapStatusText.Text = _npcapMessage?.Text ?? (status.IsNpcapInstalled ? "Installed" : "Not installed: the Map Scanner needs it.");
        _npcapStatusText.Foreground = _npcapMessage?.Brush ?? (status.IsNpcapInstalled ? SuccessBrush : WarningBrush);
        _installNpcapButton.IsVisible = !status.IsNpcapInstalled;
        _installNpcapButton.IsEnabled = !_installingNpcap;
        _installNpcapButton.Content = _installingNpcap ? "Installing…" : "Install Npcap";
        _npcapHint.IsVisible = !status.IsNpcapInstalled;

        var canStart = !_installingNpcap;
        _scannerToggleButton.Content = status.IsCapturing ? "Stop scanner" : status.IsNpcapInstalled ? "Start scanner" : "Install Npcap";
        _scannerToggleButton.Classes.Set("primary", !status.IsCapturing);
        _scannerToggleButton.Classes.Set("secondary", status.IsCapturing);
        _scannerToggleButton.IsEnabled = canStart;

        _scannerCompactButton.IsEnabled = canStart;
        _scannerCompactIcon.Data = status.IsCapturing ? StopGeometry : PlayGeometry;
        _scannerCompactDot.Fill = scannerBrush;
        ToolTip.SetTip(_scannerCompactButton, $"{scannerTitle}: {_scannerStatusText.Text}\nClick to " +
            (status.IsCapturing ? "stop the Map Scanner" : status.IsNpcapInstalled ? "start the Map Scanner" : "install Npcap"));
    }

    private async Task ToggleCaptureAsync()
    {
        if (!_captureService.IsNpcapInstalled())
        {
            await InstallNpcapAsync();
        }
        else if (_captureService.GetStatus().IsCapturing)
        {
            await StopCaptureAsync();
        }
        else
        {
            await StartCaptureAsync();
        }
    }

    private void RefreshMap()
    {
        var zoneId = _mapTracker.CurrentZoneId;
        var nowUtc = _portalSync.UtcNow;

        if (zoneId is null)
        {
            _zoneNameText.Text = "Waiting for a map change…";
            _zoneContentsStrip.Update(null);
            _zoneDetailText.Text = "Start the Map Scanner, then change map once in Albion.";
            _characterText.Text = "";
            _zoneDot.Fill = SubtleSurfaceBrush;
            _zoneDot.Stroke = PanelBorderBrush;
            _portalsSummaryText.Text = "Your current map's portals appear here.";
            UpdatePortalRows(null, Array.Empty<PortalConnection>(), nowUtc);
            UpdateEditor(null, Array.Empty<PortalConnection>(), nowUtc);
            _graphView.SetModel(null);
            _overlay.SetModel(null);
            UpdateGraphHeader(null);
            _routeCard.Update(null, nowUtc);
            return;
        }

        var zone = _zoneCatalog.Find(zoneId);
        var style = ZoneStyle(zone?.Color, zone?.Deep ?? false);
        _zoneNameText.Text = _zoneCatalog.DisplayName(zoneId);
        _zoneContentsStrip.Update(_portalSync.ContentsOf(zoneId));
        _zoneDetailText.Text = string.Join(" · ", new[] { style.Label, zone?.Tier is { } tier ? $"T{tier}" : null, zoneId }.OfType<string>());
        _characterText.Text = _mapTracker.CharacterName is { } character ? $"Playing as {character}" : "";
        _zoneDot.Fill = style.Fill;
        _zoneDot.Stroke = style.Border;

        // Walked static exits are drawn from the world data already; only portals are listed.
        var connections = _portalSync.CurrentZoneConnections
            .Where(connection => connection.IsPortal)
            .ToList();

        // Portals read from tooltips show at once, before the web app has stored them.
        var detectedPortals = _portalScanner.CurrentPortals;
        foreach (var portal in detectedPortals)
        {
            if (!connections.Any(connection => connection.Touches(portal.DestinationZoneId)))
            {
                connections.Add(new PortalConnection
                {
                    Id = $"local:{portal.DestinationZoneId}",
                    ZoneA = zoneId,
                    ZoneB = portal.DestinationZoneId,
                    Size = portal.Size,
                    SlotsLeft = portal.SlotsLeft,
                    SlotsSeenAt = portal.SlotsLeft is null ? null : portal.ReadAt,
                    ExpiresAt = portal.ExpiresAt ?? portal.ReadAt.AddHours(24),
                    ExpiresKnown = portal.ExpiresAt is not null,
                    FirstSeenAt = portal.ReadAt,
                    LastSeenAt = portal.ReadAt,
                    Source = "scan"
                });
            }
        }

        connections = connections.OrderBy(connection => connection.ExpiresAt ?? DateTime.MaxValue).ToList();
        var detected = detectedPortals.Count;

        // Each local tooltip reading not stored yet identifies one of the "????" portals.
        var unknownCount = Math.Max(0, _portalSync.CurrentZoneUnknownPortals.Count -
            connections.Count(connection => connection.Id.StartsWith("local:", StringComparison.Ordinal)));
        _portalsSummaryText.Text = connections.Count switch
        {
            0 when _portalSync.IsApiOnline == false => "Web app offline: portals will load when it is reachable.",
            0 when _zoneCatalog.IsRoadZone(zoneId) => "No open portals known here yet. Walk through one to map it.",
            0 => "No Roads portals known in this map.",
            1 => "1 open portal",
            _ => $"{connections.Count} open portals"
        } + (detected > 0 ? $" · {detected} read in game" : "") +
            (unknownCount > 0 ? $" · {unknownCount} more on the minimap (????): hover them to identify" : "");

        UpdatePortalRows(zoneId, connections, nowUtc);
        UpdateEditor(zoneId, connections, nowUtc);
        UpdateGraph(zoneId, zone, style, connections, unknownCount, nowUtc);
    }

    private void UpdatePortalRows(string? zoneId, IReadOnlyList<PortalConnection> connections, DateTime nowUtc)
    {
        var signature = string.Join("|", connections.Select(connection =>
            $"{connection.Id}:{PortalFormat.SlotsLabel(connection)}:{PortalFormat.TimeLeftLabel(connection, nowUtc)}:{connection.Id == _editorConnectionId}"));
        if (signature == _portalRowsSignature)
        {
            return;
        }

        _portalRowsSignature = signature;
        _portalRows.Children.Clear();
        if (zoneId is null)
        {
            return;
        }

        foreach (var connection in connections)
        {
            var otherId = connection.OtherEnd(zoneId);
            var other = _zoneCatalog.Find(otherId);
            var style = ZoneStyle(other?.Color, other?.Deep ?? false);
            var closing = PortalFormat.TimeLeft(connection, nowUtc) < PortalFormat.ClosingSoon;

            var name = new TextBlock
            {
                Text = _zoneCatalog.DisplayName(otherId) + (other?.Tier is { } tier ? $"  T{tier}" : ""),
                Foreground = TextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            var sizeBadge = new Border
            {
                BorderBrush = SizeBrush(connection.Size),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 1),
                MinWidth = 30,
                Child = new TextBlock
                {
                    Text = PortalFormat.SlotsLabel(connection),
                    Foreground = SizeBrush(connection.Size),
                    FontWeight = FontWeight.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            };
            var timeLeft = new TextBlock
            {
                Text = PortalFormat.TimeLeftLabel(connection, nowUtc),
                Foreground = closing ? DangerBrush : MutedBrush,
                MinWidth = 64,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };

            var row = new Button
            {
                Content = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"),
                    Children =
                    {
                        WithColumn(new Ellipse { Width = 10, Height = 10, Fill = style.Fill, Stroke = style.Border, StrokeThickness = 1.5 }, 0, new Thickness(0, 0, 10, 0), VerticalAlignment.Center),
                        WithColumn(name, 1),
                        WithColumn(sizeBadge, 2, new Thickness(8, 0, 0, 0), VerticalAlignment.Center),
                        WithColumn(timeLeft, 3, new Thickness(8, 0, 0, 0))
                    }
                }
            };
            row.Classes.Add("row");
            if (connection.Id == _editorConnectionId)
            {
                row.Background = SubtleSurfaceBrush;
            }

            var connectionId = connection.Id;
            row.Click += (_, _) => SelectConnection(connectionId);
            _portalRows.Children.Add(row);
        }
    }

    private void UpdateGraph(
        string zoneId,
        ZoneInfo? zone,
        (IBrush Fill, IBrush Border, string Label) style,
        IReadOnlyList<PortalConnection> connections,
        int unknownCount,
        DateTime nowUtc)
    {
        // The overlay always follows the player; the window's graph may be looking at
        // another map (MapBrowseHistory).
        // The route to the objective starts from the player's map on the overlay, and
        // from the map shown in the window's graph.
        var cameFromId = _mapTracker.CameFromZoneId;
        var live = BuildGraph(zoneId, zone, style, connections, unknownCount, nowUtc, live: true);
        var liveRoute = _routeCard.RouteFrom(zoneId);
        var liveSummary = _routeCard.SummaryFrom(zoneId, nowUtc);
        _overlay.SetModel(WithRoute(WithMarks(live, cameFromId, browsedFromId: null, hereId: null), liveRoute, liveSummary));

        var browseId = _browse.BrowseZoneId;
        if (browseId is null)
        {
            _graphView.SetModel(WithRoute(WithMarks(live, cameFromId, _browse.BrowsedFromZoneId, hereId: null), liveRoute, liveSummary));
        }
        else
        {
            var browseZone = _zoneCatalog.Find(browseId);
            var browseStyle = ZoneStyle(browseZone?.Color, browseZone?.Deep ?? false);
            var browsed = BuildGraph(
                browseId, browseZone, browseStyle, _portalSync.PortalsOf(browseId), _portalSync.UnknownPortalCount(browseId), nowUtc, live: false);
            _graphView.SetModel(WithRoute(
                WithMarks(browsed, cameFromId, _browse.BrowsedFromZoneId, hereId: zoneId),
                _routeCard.RouteFrom(browseId),
                _routeCard.SummaryFrom(browseId, nowUtc)));
        }

        UpdateGraphHeader(zoneId);
        _routeCard.Update(browseId ?? zoneId, nowUtc);
    }

    // The next jump of the route to the objective, and the route's summary line.
    private static GraphModel WithRoute(GraphModel model, MapRoute? route, string? summary)
    {
        if (route?.NextZoneId is not { } nextId)
        {
            return model with { RouteSummary = summary };
        }

        var note = new GraphDetail(GraphDetailKind.Note, route.Hops == 1 ? "→ destination" : $"→ route · {route.Hops} jumps left");
        return model with
        {
            RouteSummary = summary,
            Neighbors = model.Neighbors
                .Select(neighbor => neighbor.ZoneId == nextId
                    ? neighbor with { OnRoute = true, Details = neighbor.Details.Append(note).ToList() }
                    : neighbor)
                .ToList()
        };
    }

    // The maps reachable from zoneId: its known portals, its "????" and its static exits.
    // live: zoneId is the player's map (local tooltip readings in `connections`, and
    // the map walked in from shown even before its portal is stored).
    private GraphModel BuildGraph(
        string zoneId,
        ZoneInfo? zone,
        (IBrush Fill, IBrush Border, string Label) style,
        IReadOnlyList<PortalConnection> connections,
        int unknownCount,
        DateTime nowUtc,
        bool live)
    {
        var neighbors = new List<GraphNeighbor>();
        foreach (var connection in connections.Take(MaxGraphNeighbors))
        {
            var otherId = connection.OtherEnd(zoneId);
            var other = _zoneCatalog.Find(otherId);
            var otherStyle = ZoneStyle(other?.Color, other?.Deep ?? false);
            var closing = PortalFormat.TimeLeft(connection, nowUtc) < PortalFormat.ClosingSoon;
            var details = ZoneDetails(otherId, other);
            details.Add(new GraphDetail(GraphDetailKind.Slots, PortalFormat.SlotsLabel(connection)));
            details.Add(new GraphDetail(GraphDetailKind.TimeLeft, PortalFormat.TimeLeftLabel(connection, nowUtc)));

            neighbors.Add(new GraphNeighbor(
                _zoneCatalog.DisplayName(otherId),
                details,
                otherStyle.Fill,
                otherStyle.Border,
                SizeBrush(connection.Size),
                connection.Size switch { 20 => 4, 7 => 3, _ => 2 },
                DashedLine: !connection.ExpiresKnown,
                closing ? DangerBrush : MutedBrush,
                otherId,
                _portalSync.ContentsAnywhere(otherId),
                KnownPortals: _portalSync.KnownPortalCount(otherId)));
        }

        // Portals counted on the minimap whose destination is not known yet.
        for (var index = 0; index < unknownCount && neighbors.Count < MaxGraphNeighbors; index++)
        {
            neighbors.Add(new GraphNeighbor(
                "????",
                new[] { new GraphDetail(GraphDetailKind.Note, live ? "seen on minimap · hover it" : "seen on minimap") },
                UnknownFill,
                MutedBrush,
                SizeBrush(null),
                2,
                DashedLine: true,
                MutedBrush,
                ZoneId: null,
                Contents: null));
        }

        // Static exits are permanent neighbors from the world data (none in the Roads).
        foreach (var exitId in zone?.Exits ?? Array.Empty<string>())
        {
            if (neighbors.Count >= MaxGraphNeighbors)
            {
                break;
            }

            if (connections.Any(connection => connection.Touches(exitId)))
            {
                continue;
            }

            var exit = _zoneCatalog.Find(exitId);
            var exitStyle = ZoneStyle(exit?.Color, exit?.Deep ?? false);
            var details = ZoneDetails(exitId, exit);
            details.Add(new GraphDetail(GraphDetailKind.Note, "static exit"));
            neighbors.Add(new GraphNeighbor(
                _zoneCatalog.DisplayName(exitId),
                details,
                exitStyle.Fill,
                exitStyle.Border,
                StaticExitBrush,
                1.5,
                DashedLine: true,
                MutedBrush,
                exitId,
                _portalSync.ContentsAnywhere(exitId),
                KnownPortals: _portalSync.KnownPortalCount(exitId)));
        }

        // Walked in through a portal the server has not sent back yet, or into an
        // instance with no listed exits: still show where you came from.
        if (live && _mapTracker.CameFromZoneId is { } cameFromId && neighbors.All(neighbor => neighbor.ZoneId != cameFromId))
        {
            if (neighbors.Count >= MaxGraphNeighbors)
            {
                neighbors.RemoveAt(neighbors.Count - 1);
            }

            var from = _zoneCatalog.Find(cameFromId);
            var fromStyle = ZoneStyle(from?.Color, from?.Deep ?? false);
            var details = ZoneDetails(cameFromId, from);
            details.Add(new GraphDetail(GraphDetailKind.Note, "came from here"));
            neighbors.Add(new GraphNeighbor(
                _zoneCatalog.DisplayName(cameFromId),
                details,
                fromStyle.Fill,
                fromStyle.Border,
                MutedBrush,
                1.5,
                DashedLine: true,
                MutedBrush,
                cameFromId,
                _portalSync.ContentsAnywhere(cameFromId),
                KnownPortals: _portalSync.KnownPortalCount(cameFromId)));
        }

        // The quality is left out when the type already says it ("Deep road", "Road (hideout zone)").
        var centerDetails = ZoneDetails(zoneId, zone)
            .Where(detail => detail.Kind != GraphDetailKind.Quality || !style.Label.Contains(detail.Text, StringComparison.OrdinalIgnoreCase))
            .Prepend(new GraphDetail(GraphDetailKind.Type, style.Label))
            .ToList();
        return new GraphModel(
            _zoneCatalog.DisplayName(zoneId),
            centerDetails,
            style.Fill,
            Brushes.White,
            _portalSync.ContentsAnywhere(zoneId),
            neighbors,
            CenterKnownPortals: _portalSync.KnownPortalCount(zoneId),
            CenterIsHere: live);
    }

    // Highlights: the player's own map while looking around, then the map walked in
    // from in game, then the map centered just before.
    private static GraphModel WithMarks(GraphModel model, string? cameFromId, string? browsedFromId, string? hereId)
    {
        GraphNeighbor Mark(GraphNeighbor neighbor)
        {
            var id = neighbor.ZoneId;
            if (id is null)
            {
                return neighbor;
            }

            if (id == hereId)
            {
                return neighbor with
                {
                    Mark = GraphMark.Here,
                    Details = neighbor.Details.Append(new GraphDetail(GraphDetailKind.Note, "you are here")).ToList()
                };
            }

            return neighbor with
            {
                Mark = id == cameFromId ? GraphMark.CameFrom : id == browsedFromId ? GraphMark.BrowsedFrom : GraphMark.None
            };
        }

        return model with { Neighbors = model.Neighbors.Select(Mark).ToList() };
    }

    private void UpdateGraphHeader(string? liveZoneId)
    {
        var browseId = _browse.BrowseZoneId;
        _graphTitleText.Text = (browseId is null
            ? "Maps you can reach"
            : $"Looking at {_zoneCatalog.DisplayName(browseId)} · known portals").ToUpperInvariant();
        _backButton.IsEnabled = _browse.CanGoBack;
        _forwardButton.IsEnabled = _browse.CanGoForward;
        _hereButton.IsVisible = browseId is not null && liveZoneId is not null;
    }

    // Moves the window's graph (a click, back, forward or "My map"), then redraws it.
    private void Browse(Action<MapBrowseHistory, string?> move)
    {
        move(_browse, _mapTracker.CurrentZoneId);
        if (_browse.BrowseZoneId is not null)
        {
            _ = _portalSync.LoadAllMapsAsync();
        }

        RefreshMap();
    }

    private void ApplyGraphOptions()
    {
        _graphView.Options = new GraphOptions(new HashSet<string>(), ScaleWithSize: false, _settingsService.Current.ShowKnownPortalCount);
    }

    // Tier and quality from the web map (player edits included), else from the game data.
    private List<GraphDetail> ZoneDetails(string zoneId, ZoneInfo? zone)
    {
        var contents = _portalSync.ContentsAnywhere(zoneId);
        var details = new List<GraphDetail>();
        if ((contents?.Tier ?? zone?.Tier) is { } tier)
        {
            details.Add(new GraphDetail(GraphDetailKind.Tier, $"T{tier}"));
        }

        if ((contents?.Quality ?? zone?.Quality) is { Length: > 0 } quality)
        {
            details.Add(new GraphDetail(GraphDetailKind.Quality, zone?.Color == "black" ? $"Q{quality}" : quality));
        }

        return details;
    }

    private void UpdateEditor(string? zoneId, IReadOnlyList<PortalConnection> connections, DateTime nowUtc)
    {
        var selected = _selectedConnectionId is null
            ? null
            : connections.FirstOrDefault(connection => connection.Id == _selectedConnectionId);
        var lastUsed = _portalSync.LastUsedPortal;
        var target = selected;
        if (target is null && lastUsed is not null && zoneId is not null && lastUsed.Touches(zoneId))
        {
            target = connections.FirstOrDefault(connection => connection.Id == lastUsed.Id) ?? lastUsed;
        }

        if (target is null)
        {
            _editorCard.IsVisible = false;
            _editorConnectionId = null;
            return;
        }

        _editorCard.IsVisible = true;
        if (target.Id != _editorConnectionId)
        {
            _editorConnectionId = target.Id;
            _editorSize = target.Size;
            _editorSizeTouched = false;
            _timeLeftTextBox.Text = "";
            _editorStatusText.Text = "";
            ResetRemoveButton();
        }

        if (!_editorSizeTouched)
        {
            _editorSize = target.Size;
        }

        var timeLeft = PortalFormat.TimeLeftLabel(target, nowUtc) + (target.ExpiresKnown ? "" : " (estimate)");
        var reporter = string.IsNullOrWhiteSpace(target.ReportedBy) ? "" : $" · by {target.ReportedBy}";
        _editorHeadingText.Text = selected is null ? "PORTAL YOU JUST USED" : "SELECTED PORTAL";
        _editorTitleText.Text = $"{_zoneCatalog.DisplayName(target.ZoneA)}  ⇄  {_zoneCatalog.DisplayName(target.ZoneB)}";
        var uses = target.TimesSeen > 0 ? $"used {target.TimesSeen}×" : "read in game";
        var slots = target.SlotsLeft is { } slotsLeft ? $" · {slotsLeft}/{PortalFormat.SizeLabel(target.Size)} slots free" : "";
        _editorDetailText.Text = $"Closes in {timeLeft}{slots} · {uses}{reporter}";

        // A portal whose closing time was read in game stays until it closes (the web app refuses the delete).
        _removePortalButton.IsVisible = !target.IsPortal || !target.ExpiresKnown;
        UpdateSizeButtons();
    }

    private void UpdateSizeButtons()
    {
        for (var index = 0; index < _sizeButtons.Length; index++)
        {
            var button = _sizeButtons[index];
            var size = PortalSizes[index];
            var active = size == _editorSize;
            var brush = SizeBrush(size);
            button.BorderBrush = active ? brush : PanelBorderBrush;
            button.Foreground = active ? brush : MutedBrush;
            button.FontWeight = active ? FontWeight.Bold : FontWeight.Normal;
        }
    }

    private void SelectConnection(string connectionId)
    {
        // Detected portals become editable once the web app has stored them.
        if (connectionId.StartsWith("local:", StringComparison.Ordinal))
        {
            return;
        }

        _selectedConnectionId = connectionId;
        RefreshMap();
    }

    private async Task SavePortalAsync()
    {
        if (_editorConnectionId is null)
        {
            return;
        }

        var timeText = _timeLeftTextBox.Text ?? "";
        var minutes = PortalFormat.ParseTimeLeft(timeText);
        if (!string.IsNullOrWhiteSpace(timeText) && minutes is null)
        {
            ShowEditorStatus("Time left looks like 3:12, 3h12 or 45m.", DangerBrush);
            return;
        }

        if (!_editorSizeTouched && minutes is null)
        {
            ShowEditorStatus("Pick a size or type the time left.", MutedBrush);
            return;
        }

        _savePortalButton.IsEnabled = false;
        try
        {
            await _portalSync.UpdatePortalAsync(
                _editorConnectionId,
                _editorSizeTouched ? _editorSize : null,
                clearSize: _editorSizeTouched && _editorSize is null,
                minutes);
            _editorSizeTouched = false;
            _timeLeftTextBox.Text = "";
            ShowEditorStatus("Saved. Everyone on the map sees it now.", SuccessBrush);
        }
        catch (Exception exception)
        {
            ShowEditorStatus(exception.Message, DangerBrush);
        }
        finally
        {
            _savePortalButton.IsEnabled = true;
            RefreshMap();
        }
    }

    private async Task RemovePortalAsync()
    {
        if (_editorConnectionId is null)
        {
            return;
        }

        if (!_confirmRemove)
        {
            _confirmRemove = true;
            _removePortalButton.Content = "Confirm remove";
            _removePortalButton.Foreground = DangerBrush;
            return;
        }

        try
        {
            await _portalSync.DeletePortalAsync(_editorConnectionId);
            _selectedConnectionId = null;
        }
        catch (Exception exception)
        {
            ShowEditorStatus(exception.Message, DangerBrush);
        }
        finally
        {
            ResetRemoveButton();
            RefreshMap();
        }
    }

    private void ResetRemoveButton()
    {
        _confirmRemove = false;
        _removePortalButton.Content = "Remove";
        _removePortalButton.ClearValue(ForegroundProperty);
    }

    private void ShowEditorStatus(string message, IBrush brush)
    {
        _editorStatusText.Text = message;
        _editorStatusText.Foreground = brush;
    }

    private async Task StartCaptureAsync()
    {
        if (_signedIn != true)
        {
            return;
        }

        try
        {
            _scannerMessage = null;
            await _captureService.StartAsync();
        }
        catch (Exception exception)
        {
            _scannerMessage = exception.Message;
            _logService.Error("Could not start the Map Scanner", exception);
        }

        RefreshStatus();
    }

    // Runs the Npcap setup (NpcapInstaller), then starts the Map Scanner once Npcap is there.
    private async Task InstallNpcapAsync()
    {
        if (_installingNpcap)
        {
            return;
        }

        // Npcap may have been installed outside the app since it was checked.
        _npcapMessage = null;
        if (!_captureService.RecheckNpcap())
        {
            _installingNpcap = true;
            var progress = new Progress<string>(text =>
            {
                _npcapMessage = (text, TextBrush);
                RefreshStatus();
            });
            try
            {
                var result = await NpcapInstaller.InstallAsync(progress);
                var installed = _captureService.RecheckNpcap();
                _logService.Information($"Npcap setup: {result}, Npcap {(installed ? "found" : "not found")}.");
                _npcapMessage = (result, installed) switch
                {
                    (NpcapSetupResult.RestartWindows, _) => ("Npcap is installed. Restart Windows to finish, then start the scanner.", WarningBrush),
                    (_, true) => null,
                    (NpcapSetupResult.Cancelled, _) => ("The Npcap setup was cancelled.", WarningBrush),
                    _ => ("The Npcap setup ended but Npcap was not found. Try again, or install it from npcap.com.", DangerBrush)
                };
            }
            catch (Exception exception)
            {
                _logService.Error("Could not install Npcap", exception);
                _npcapMessage = ($"Npcap was not installed: {exception.Message}", DangerBrush);
            }
            finally
            {
                _installingNpcap = false;
            }
        }

        RefreshStatus();
        if (_npcapMessage is null && _captureService.IsNpcapInstalled())
        {
            await StartCaptureAsync();
            if (!_captureService.GetStatus().IsCapturing && _scannerMessage is not null)
            {
                _scannerMessage += " Restart Albion Portaler to finish the Npcap setup.";
                RefreshStatus();
            }
        }
    }

    private async Task StopCaptureAsync()
    {
        await _captureService.StopAsync();
        RefreshStatus();
    }

    private void LoadSettingsIntoForm()
    {
        var settings = _settingsService.Current;
        _apiBaseUrlTextBox.Text = settings.ApiBaseUrl;
        _accessKeyTextBox.Text = settings.AccessKey;
        _startOnLaunchCheckBox.IsChecked = settings.StartScannerOnLaunch;
        _shareCharacterCheckBox.IsChecked = settings.ShareCharacterName;
        _readTooltipsCheckBox.IsChecked = settings.ReadPortalTooltips;
        _scanMinimapCheckBox.IsChecked = settings.ScanMinimapPortals;
        _countNetworkPortalsCheckBox.IsChecked = settings.CountPortalsFromNetwork;
        _debugCaptureCheckBox.IsChecked = settings.DebugPacketCaptureEnabled;
    }

    private async Task SaveSettingsAsync()
    {
        var url = (_apiBaseUrlTextBox.Text ?? "").Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            _settingsStatusText.Text = "Enter the web app URL, e.g. http://localhost:3100";
            _settingsStatusText.Foreground = DangerBrush;
            return;
        }

        await _settingsService.SaveAsync(new ClientSettings
        {
            ApiBaseUrl = url,
            AccessKey = _accessKeyTextBox.Text ?? "",
            AccountToken = _settingsService.Current.AccountToken,
            AccountUsername = _settingsService.Current.AccountUsername,
            StartScannerOnLaunch = _startOnLaunchCheckBox.IsChecked == true,
            ShareCharacterName = _shareCharacterCheckBox.IsChecked == true,
            ReadPortalTooltips = _readTooltipsCheckBox.IsChecked == true,
            ScanMinimapPortals = _scanMinimapCheckBox.IsChecked == true,
            CountPortalsFromNetwork = _countNetworkPortalsCheckBox.IsChecked == true,
            DebugPacketCaptureEnabled = _debugCaptureCheckBox.IsChecked == true,
            Overlay = _settingsService.Current.Overlay,
            SidebarCollapsed = _settingsService.Current.SidebarCollapsed,
            ShowKnownPortalCount = _settingsService.Current.ShowKnownPortalCount,
            Route = _settingsService.Current.Route
        });

        _settingsStatusText.Text = "Saved.";
        _settingsStatusText.Foreground = SuccessBrush;
    }

    // Shown instead of the app until the player signs in: every scan belongs to an account.
    private Control BuildSignInScreen()
    {
        _signInButton.Classes.Add("primary");
        _signInButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        _signInButton.HorizontalContentAlignment = HorizontalAlignment.Center;
        _signInButton.Padding = new Thickness(12, 9);
        _createAccountButton.Classes.Add("secondary");
        _createAccountButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        _createAccountButton.HorizontalContentAlignment = HorizontalAlignment.Center;
        _changeServerButton.Classes.Add("secondary");
        _signInServerPanel.Children.Add(StackedField("Web app URL", _signInServerTextBox));

        var titleBar = new Border
        {
            Background = BackgroundBrush,
            Height = TitleBarHeight,
            Padding = new Thickness(24, 0, 12, 0),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 2,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    WindowButton(Icons.Minimize, "Minimize", () => WindowState = WindowState.Minimized),
                    WindowButton(Icons.Maximize, "Maximize or restore", ToggleMaximize),
                    WindowButton(Icons.Close, "Close", Close, isClose: true)
                }
            }
        };
        MakeDragArea(titleBar);

        var brand = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            Children =
            {
                new Border
                {
                    Width = 36,
                    Height = 36,
                    CornerRadius = new CornerRadius(9),
                    Background = Brush.Parse("#12343A"),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new Ellipse { Width = 14, Height = 14, Fill = PrimaryBrush }
                },
                new TextBlock
                {
                    Text = "Albion Portaler",
                    FontSize = 22,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = TextBrush,
                    VerticalAlignment = VerticalAlignment.Center
                }
            }
        };

        var intro = MutedText("Sign in to map portals. Your scans are credited to your account and show on your profile.");
        intro.TextAlignment = TextAlignment.Center;

        var serverRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Children = { WithColumn(_signInServerText, 0), WithColumn(_changeServerButton, 1, new Thickness(8, 0, 0, 0)) }
        };

        var form = Card(new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = "Sign in", FontSize = 18, FontWeight = FontWeight.SemiBold, Foreground = TextBrush },
                StackedField("Username", _accountUsernameTextBox),
                StackedField("Password", _accountPasswordTextBox),
                _accountStatusText,
                _signInButton,
                serverRow,
                _signInServerPanel
            }
        });

        var noAccount = MutedText("No account yet?");
        noAccount.HorizontalAlignment = HorizontalAlignment.Center;

        var column = new StackPanel
        {
            Width = 380,
            Spacing = 20,
            Margin = new Thickness(0, 0, 0, TitleBarHeight),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                brand,
                intro,
                form,
                new StackPanel { Spacing = 8, Children = { noAccount, _createAccountButton } }
            }
        };

        return new DockPanel
        {
            Background = BackgroundBrush,
            Children = { Docked(titleBar, Dock.Top), new ScrollViewer { Content = column } }
        };
    }

    private void RefreshAccount()
    {
        var username = _accountService.Username;
        var signedIn = username is not null;
        _signInButton.IsEnabled = !_signingIn;
        _signInButton.Content = _signingIn ? "Signing in…" : "Sign in";
        _signInServerText.Text = $"Server: {_settingsService.Current.ApiBaseUrl}";
        if (_accountService.SessionExpired && !signedIn)
        {
            _accountStatusText.Text = "Your session expired. Sign in again.";
            _accountStatusText.Foreground = WarningBrush;
        }

        _accountStatusText.IsVisible = !string.IsNullOrEmpty(_accountStatusText.Text);

        if (_signedIn == signedIn)
        {
            return;
        }

        var wasSignedOut = _signedIn == false;
        _signedIn = signedIn;
        _appContent.IsVisible = signedIn;
        _signInScreen.IsVisible = !signedIn;
        if (!signedIn)
        {
            // Signed out or expired: nothing is scanned until the player signs in again.
            _mapSearch.Close();
            _profilePage = null;
            _signInServerTextBox.Text = _settingsService.Current.ApiBaseUrl;
            if (_captureService.GetStatus().IsCapturing)
            {
                _ = StopCaptureAsync();
            }

            if (IsVisible)
            {
                _accountUsernameTextBox.Focus();
            }
        }
        else if (wasSignedOut)
        {
            // Signed in from the sign-in screen: the app opens now.
            _accountStatusText.Text = "";
            _signInServerPanel.IsVisible = false;
            _apiBaseUrlTextBox.Text = _settingsService.Current.ApiBaseUrl;
            ShowMapPage();
            if (_settingsService.Current.StartScannerOnLaunch && _captureService.IsNpcapInstalled() && !_captureService.GetStatus().IsCapturing)
            {
                _ = StartCaptureAsync();
            }
        }
    }

    private async Task SignOutAsync()
    {
        await _accountService.SignOutAsync();
        _accountStatusText.Text = "Signed out.";
        _accountStatusText.Foreground = MutedBrush;
        RefreshAccount();
    }

    private async Task SignInAsync()
    {
        var username = (_accountUsernameTextBox.Text ?? "").Trim();
        var password = _accountPasswordTextBox.Text ?? "";
        var url = (_signInServerTextBox.Text ?? "").Trim().TrimEnd('/');
        if (_signingIn)
        {
            return;
        }

        if (username.Length == 0 || password.Length == 0)
        {
            ShowSignInError("Enter your username and password.");
            return;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            _signInServerPanel.IsVisible = true;
            ShowSignInError("Enter the web app URL, e.g. http://localhost:3100");
            return;
        }

        _signingIn = true;
        _accountStatusText.Text = "";
        RefreshAccount();
        try
        {
            await _accountService.SignInAsync(url, username, password);
            _accountPasswordTextBox.Text = "";
        }
        catch (ApiClientException exception)
        {
            _accountStatusText.Text = exception.StatusCode switch
            {
                401 => "Wrong username or password.",
                null => $"Cannot reach {url}. Check the server address.",
                _ => exception.Message
            };
            _accountStatusText.Foreground = DangerBrush;
        }
        finally
        {
            _signingIn = false;
            RefreshAccount();
        }
    }

    private void ShowSignInError(string message)
    {
        _accountStatusText.Text = message;
        _accountStatusText.Foreground = DangerBrush;
        RefreshAccount();
    }

    // A page of the web app in the default browser, e.g. "signup".
    private void OpenWebPage(string path, string? baseUrl = null)
    {
        // Only a web address is handed to the shell, never a typed path or command.
        var root = Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? baseUrl!
            : _settingsService.Current.ApiBaseUrl;
        var url = $"{root.TrimEnd('/')}/{path}";
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch (Exception exception)
        {
            _logService.Warning($"Could not open {url}: {exception.Message}");
        }
    }

    private void RefreshLogs()
    {
        _logsTextBox.Text = string.Join(Environment.NewLine, _logService.GetRecentEntries());
    }

    private void AppendLog(LogEntry entry)
    {
        _logsTextBox.Text = string.IsNullOrEmpty(_logsTextBox.Text)
            ? entry.ToString()
            : _logsTextBox.Text + Environment.NewLine + entry;
        _logsTextBox.CaretIndex = _logsTextBox.Text.Length;
    }

    private void OpenDataFolder()
    {
        try
        {
            AppPaths.EnsureDataDirectory();
            Process.Start(new ProcessStartInfo { FileName = AppPaths.DataDirectory, UseShellExecute = true });
        }
        catch (Exception exception)
        {
            _logService.Warning($"Could not open {AppPaths.DataDirectory}: {exception.Message}");
        }
    }

    // Game data only (no chests or gathering spots) for the map search while the web app is unreachable.
    private IReadOnlyList<MapContents> OfflineMaps()
    {
        return _zoneCatalog.All
            .Where(zone => zone.Color != "other")
            .Select(zone => new MapContents
            {
                Id = zone.Id,
                Name = zone.Name,
                Type = zone.Type,
                Color = zone.Color,
                Deep = zone.Deep,
                Tier = zone.Tier,
                Quality = zone.Quality
            })
            .ToList();
    }

    private Button SidebarButton(string label, string iconData, string shortcut)
    {
        var button = new Button { Content = SidebarButtonContent(label, iconData, shortcut, trackLabels: true, showLabels: true) };
        button.Classes.Add("side");
        ToolTip.SetTip(button, $"{label} ({shortcut})");
        return button;
    }

    // Icon, label and shortcut hint; the label and hint hide when the sidebar is collapsed.
    private Control SidebarButtonContent(string label, string iconData, string shortcut, bool trackLabels, bool showLabels)
    {
        var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), IsVisible = showLabels };
        var hint = new TextBlock
        {
            Text = shortcut,
            FontSize = 11,
            FontWeight = FontWeight.Normal,
            Foreground = Brush.Parse("#64748B"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
            IsVisible = showLabels
        };
        if (trackLabels)
        {
            _sidebarLabels.Add(text);
            _sidebarLabels.Add(hint);
        }

        return new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            Children =
            {
                new PathIcon { Width = 18, Height = 18, Data = Geometry.Parse(iconData), VerticalAlignment = VerticalAlignment.Center },
                WithColumn(text, 1),
                WithColumn(hint, 2)
            }
        };
    }

    // Material Design Icons (24×24 viewBox), drawn with PathIcon.
    private static class Icons
    {
        public const string Map = "M15,19L9,16.89V5L15,7.11M20.5,3C20.44,3 20.39,3 20.34,3L15,5.1L9,3L3.36,4.9C3.15,4.97 3,5.15 3,5.38V20.5A0.5,0.5 0 0,0 3.5,21C3.55,21 3.61,21 3.66,20.97L9,18.9L15,21L20.64,19.1C20.85,19 21,18.85 21,18.62V3.5A0.5,0.5 0 0,0 20.5,3Z";
        public const string Search = "M9.5,3A6.5,6.5 0 0,1 16,9.5C16,11.11 15.41,12.59 14.44,13.73L14.71,14H15.5L20.5,19L19,20.5L14,15.5V14.71L13.73,14.44C12.59,15.41 11.11,16 9.5,16A6.5,6.5 0 0,1 3,9.5A6.5,6.5 0 0,1 9.5,3M9.5,5C7,5 5,7 5,9.5C5,12 7,14 9.5,14C12,14 14,12 14,9.5C14,7 12,5 9.5,5Z";
        public const string History = "M13.5,8H12V13L16.28,15.54L17,14.33L13.5,12.25V8M13,3A9,9 0 0,0 4,12H1L4.96,16.03L9,12H6A7,7 0 0,1 13,5A7,7 0 0,1 20,12A7,7 0 0,1 13,19C11.07,19 9.32,18.21 8.06,16.94L6.64,18.36C8.27,20 10.5,21 13,21A9,9 0 0,0 22,12A9,9 0 0,0 13,3Z";
        public const string Logs = "M20,19V7H4V19H20M20,3A2,2 0 0,1 22,5V19A2,2 0 0,1 20,21H4A2,2 0 0,1 2,19V5C2,3.89 2.9,3 4,3H20M13,17V15H18V17H13M9.58,13L5.57,9H8.4L11.7,12.3C12.09,12.69 12.09,13.33 11.7,13.72L8.42,17H5.59L9.58,13Z";
        public const string Profile = "M12,19.2C9.5,19.2 7.29,17.92 6,16C6.03,14 10,12.9 12,12.9C14,12.9 17.97,14 18,16C16.71,17.92 14.5,19.2 12,19.2M12,5A3,3 0 0,1 15,8A3,3 0 0,1 12,11A3,3 0 0,1 9,8A3,3 0 0,1 12,5M12,2A10,10 0 0,0 2,12A10,10 0 0,0 12,22A10,10 0 0,0 22,12C22,6.47 17.5,2 12,2Z";
        public const string Settings = "M12,15.5A3.5,3.5 0 0,1 8.5,12A3.5,3.5 0 0,1 12,8.5A3.5,3.5 0 0,1 15.5,12A3.5,3.5 0 0,1 12,15.5M19.43,12.97C19.47,12.65 19.5,12.33 19.5,12C19.5,11.67 19.47,11.34 19.43,11L21.54,9.37C21.73,9.22 21.78,8.95 21.66,8.73L19.66,5.27C19.54,5.05 19.27,4.96 19.05,5.05L16.56,6.05C16.04,5.66 15.5,5.32 14.87,5.07L14.5,2.42C14.46,2.18 14.25,2 14,2H10C9.75,2 9.54,2.18 9.5,2.42L9.13,5.07C8.5,5.32 7.96,5.66 7.44,6.05L4.95,5.05C4.73,4.96 4.46,5.05 4.34,5.27L2.34,8.73C2.21,8.95 2.27,9.22 2.46,9.37L4.57,11C4.53,11.34 4.5,11.67 4.5,12C4.5,12.33 4.53,12.65 4.57,12.97L2.46,14.63C2.27,14.78 2.21,15.05 2.34,15.27L4.34,18.73C4.46,18.95 4.73,19.03 4.95,18.95L7.44,17.94C7.96,18.34 8.5,18.68 9.13,18.93L9.5,21.58C9.54,21.82 9.75,22 10,22H14C14.25,22 14.46,21.82 14.5,21.58L14.87,18.93C15.5,18.67 16.04,18.34 16.56,17.94L19.05,18.95C19.27,19.03 19.54,18.95 19.66,18.73L21.66,15.27C21.78,15.05 21.73,14.78 21.54,14.63L19.43,12.97Z";
        public const string Collapse = "M18.41,7.41L17,6L11,12L17,18L18.41,16.59L13.83,12L18.41,7.41M12.41,7.41L11,6L5,12L11,18L12.41,16.59L7.83,12L12.41,7.41Z";
        public const string Expand = "M5.59,7.41L7,6L13,12L7,18L5.59,16.59L10.17,12L5.59,7.41M11.59,7.41L13,6L19,12L13,18L11.59,16.59L16.17,12L11.59,7.41Z";
        public const string Play = "M8,5.14V19.14L19,12.14L8,5.14Z";
        public const string Stop = "M18,18H6V6H18V18Z";
        public const string Minimize = "M2,11H22V13H2Z";
        public const string Maximize = "M3,3H21V21H3V3M5,5V19H19V5H5Z";
        public const string Back = "M15.41,16.58L10.83,12L15.41,7.41L14,6L8,12L14,18L15.41,16.58Z";
        public const string Forward = "M8.59,16.58L13.17,12L8.59,7.41L10,6L16,12L10,18L8.59,16.58Z";
        public const string MyMap = "M12,8A4,4 0 0,1 16,12A4,4 0 0,1 12,16A4,4 0 0,1 8,12A4,4 0 0,1 12,8M3.05,13H1V11H3.05C3.5,6.83 6.83,3.5 11,3.05V1H13V3.05C17.17,3.5 20.5,6.83 20.95,11H23V13H20.95C20.5,17.17 17.17,20.5 13,20.95V23H11V20.95C6.83,20.5 3.5,17.17 3.05,13M12,5A7,7 0 0,0 5,12A7,7 0 0,0 12,19A7,7 0 0,0 19,12A7,7 0 0,0 12,5Z";
        public const string Close = "M19,6.41L17.59,5L12,10.59L6.41,5L5,6.41L10.59,12L5,17.59L6.41,19L12,13.41L17.59,19L19,17.59L13.41,12L19,6.41Z";
    }

    // The graph card's back / forward / "My map" buttons.
    private static Button GraphNavButton(string icon, string tip, string? label = null)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        content.Children.Add(new PathIcon { Data = Geometry.Parse(icon), Width = 14, Height = 14 });
        if (label is not null)
        {
            content.Children.Add(new TextBlock { Text = label, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
        }

        var button = new Button { Content = content, Padding = new Thickness(label is null ? 6 : 9, 4) };
        button.Classes.Add("secondary");
        ToolTip.SetTip(button, tip);
        return button;
    }

    private static TextBlock MutedText(string text = "")
    {
        return new TextBlock { Text = text, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap };
    }

    private static TextBlock SectionLabel(string text)
    {
        return new TextBlock
        {
            Text = text.ToUpperInvariant(),
            FontSize = 11,
            FontWeight = FontWeight.SemiBold,
            Foreground = MutedBrush,
            LetterSpacing = 0.8
        };
    }

    private static Border Card(Control content)
    {
        var card = new Border { Child = content };
        StyleCard(card);
        return card;
    }

    private static void StyleCard(Border card)
    {
        card.Background = SurfaceBrush;
        card.BorderBrush = PanelBorderBrush;
        card.BorderThickness = new Thickness(1);
        card.CornerRadius = new CornerRadius(8);
        card.Padding = new Thickness(16);
    }

    // A label above its input, for narrow forms like the sign-in screen.
    private static Control StackedField(string label, Control input)
    {
        input.HorizontalAlignment = HorizontalAlignment.Stretch;
        return new StackPanel
        {
            Spacing = 6,
            Children = { new TextBlock { Text = label, Foreground = TextBrush, FontWeight = FontWeight.SemiBold }, input }
        };
    }

    private static Control FormField(string label, Control input)
    {
        input.HorizontalAlignment = HorizontalAlignment.Stretch;
        return new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("170,*"),
            Children =
            {
                WithColumn(new TextBlock { Text = label, Foreground = TextBrush, FontWeight = FontWeight.SemiBold }, 0, verticalAlignment: VerticalAlignment.Center),
                WithColumn(input, 1)
            }
        };
    }

    private static Control LegendItem(Control swatch, string label)
    {
        swatch.VerticalAlignment = VerticalAlignment.Center;
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(0, 8, 16, 0),
            Children = { swatch, new TextBlock { Text = label, Foreground = MutedBrush, FontSize = 12 } }
        };
    }

    private static T WithColumn<T>(T control, int column, Thickness? margin = null, VerticalAlignment? verticalAlignment = null)
        where T : Control
    {
        Grid.SetColumn(control, column);
        if (margin.HasValue)
        {
            control.Margin = margin.Value;
        }

        if (verticalAlignment.HasValue)
        {
            control.VerticalAlignment = verticalAlignment.Value;
        }

        return control;
    }

    private static T WithAlignment<T>(T control, VerticalAlignment verticalAlignment)
        where T : Control
    {
        control.VerticalAlignment = verticalAlignment;
        return control;
    }

    private static T Docked<T>(T control, Dock dock)
        where T : Control
    {
        DockPanel.SetDock(control, dock);
        return control;
    }

    // A borderless window maximized on Windows overflows the screen by its resize frame;
    // padding the content by that margin keeps the edges on screen.
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == OffScreenMarginProperty && Content is Control content)
        {
            content.Margin = OffScreenMargin;
        }
    }
}
