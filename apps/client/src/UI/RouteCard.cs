using AlbionPortaler.Client.Models;
using AlbionPortaler.Client.Services;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using static AlbionPortaler.Client.UI.Palette;

namespace AlbionPortaler.Client.UI;

// The Map page's Route card: what the player is looking for (a safe zone, a black
// zone of some tier and quality, a map by name…) and the way there from the map shown
// in the graph. The choices are saved in ClientSettings.Route; the web app computes
// the routes (RouteService).
public sealed class RouteCard : StackPanel
{
    private static readonly (string Key, string Label)[] Objectives =
    {
        (RouteQuery.None, "No route"),
        (RouteQuery.Safe, "Safe zone"),
        (RouteQuery.Blue, "Blue zone"),
        (RouteQuery.Yellow, "Yellow zone"),
        (RouteQuery.Red, "Red zone"),
        (RouteQuery.Black, "Black zone"),
        (RouteQuery.Road, "Road of Avalon"),
        (RouteQuery.Name, "Map by name")
    };

    private static readonly Dictionary<string, string> SafeKindLabels = new()
    {
        ["blue"] = "Blue",
        ["yellow"] = "Yellow",
        ["rest"] = "Rest",
        ["smuggler"] = "Smuggler's Den",
        ["city"] = "City"
    };

    // Tier choices: "Any tier", then T3 to T8.
    private const int LowestTier = 3;
    private const int HighestTier = 8;

    private readonly SettingsService _settingsService;
    private readonly RouteService _routeService;
    private readonly ZoneCatalog _zoneCatalog;
    private readonly PortalSyncService _portalSync;
    private readonly DispatcherTimer _applyTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };

    private readonly ComboBox _objectiveCombo = Combo(Objectives.Select(objective => objective.Label));
    private readonly WrapPanel _safePanel = new() { Orientation = Orientation.Horizontal };
    private readonly Dictionary<string, CheckBox> _safeChecks = new();
    private readonly ComboBox _tierCombo = Combo(
        Enumerable.Range(LowestTier, HighestTier - LowestTier + 1).Select(tier => $"T{tier}").Prepend("Any tier"));
    private readonly CheckBox _tierOrHigherCheck = new() { Content = "or higher", MinWidth = 0 };
    private readonly ComboBox _qualityCombo = Combo(Array.Empty<string>());
    private readonly CheckBox _qualityOrHigherCheck = new() { Content = "or higher", MinWidth = 0 };
    private readonly Grid _filterPanel;
    private readonly TextBox _nameBox = new() { Watermark = "Part of the name, e.g. qii at" };
    private readonly ComboBox _preferCombo = Combo(new[] { "Shortest way", "Safest way" });
    private readonly ComboBox _partyCombo = Combo(new[] { "1–2 players", "Up to 7 players", "Up to 20 players" });
    private readonly ComboBox _showCombo = Combo(new[] { "The 3 nearest", "All within" });
    private readonly ComboBox _hopsCombo = Combo(
        Enumerable.Range(1, RouteQuery.MaxHops).Select(hops => hops == 1 ? "1 jump" : $"{hops} jumps"));
    private readonly Grid _optionsPanel;
    private readonly TextBlock _statusText = new() { Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _destinationRows = new() { Spacing = 1 };
    private readonly ScrollViewer _destinationScroll;
    private readonly TextBlock _summaryText = new() { Foreground = TextBrush, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _warningText = new() { Foreground = WarningBrush, FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _stepRows = new() { Spacing = 0 };
    private readonly StackPanel _routePanel;

    // The destination picked in the list; the nearest one when null or gone.
    private string? _targetId;
    private string _signature = "";
    private bool _loading;

    public RouteCard(SettingsService settingsService, RouteService routeService, ZoneCatalog zoneCatalog, PortalSyncService portalSync)
    {
        _settingsService = settingsService;
        _routeService = routeService;
        _zoneCatalog = zoneCatalog;
        _portalSync = portalSync;
        Spacing = 8;

        foreach (var kind in RouteQuery.SafeKinds)
        {
            var check = new CheckBox { Content = SafeKindLabels[kind], MinWidth = 0, Margin = new Thickness(0, 0, 12, 0) };
            check.IsCheckedChanged += (_, _) => OnEdited();
            _safeChecks[kind] = check;
            _safePanel.Children.Add(check);
        }

        _filterPanel = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            Children =
            {
                Cell(_tierCombo, 0, 0),
                Cell(_tierOrHigherCheck, 0, 1, new Thickness(10, 0, 0, 0)),
                Cell(_qualityCombo, 1, 0, new Thickness(0, 6, 0, 0)),
                Cell(_qualityOrHigherCheck, 1, 1, new Thickness(10, 6, 0, 0))
            }
        };
        _optionsPanel = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            Children =
            {
                Cell(_preferCombo, 0, 0, new Thickness(0, 0, 3, 0)),
                Cell(_partyCombo, 0, 1, new Thickness(3, 0, 0, 0)),
                Cell(_showCombo, 1, 0, new Thickness(0, 6, 3, 0)),
                Cell(_hopsCombo, 1, 1, new Thickness(3, 6, 0, 0))
            }
        };
        ToolTip.SetTip(_preferCombo, "Safest: as few red, black and Roads maps as possible, then as few jumps");
        ToolTip.SetTip(_partyCombo, "Portals known to be too small for the party are not used");
        ToolTip.SetTip(_showCombo, "The nearest matches, or every match within a number of jumps");

        _destinationScroll = new ScrollViewer { MaxHeight = 190, Content = _destinationRows };
        _routePanel = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                _destinationScroll,
                new Border
                {
                    BorderBrush = PanelBorderBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10, 8),
                    Child = new StackPanel { Spacing = 4, Children = { _summaryText, _warningText, _stepRows } }
                }
            }
        };

        Children.Add(new TextBlock
        {
            Text = "ROUTE",
            FontSize = 11,
            FontWeight = FontWeight.SemiBold,
            Foreground = MutedBrush,
            LetterSpacing = 0.8
        });
        Children.Add(_objectiveCombo);
        Children.Add(_safePanel);
        Children.Add(_filterPanel);
        Children.Add(_nameBox);
        Children.Add(_optionsPanel);
        Children.Add(_statusText);
        Children.Add(_routePanel);

        foreach (var combo in new[] { _objectiveCombo, _tierCombo, _qualityCombo, _preferCombo, _partyCombo, _showCombo, _hopsCombo })
        {
            combo.SelectionChanged += (_, _) => OnEdited();
        }

        _tierOrHigherCheck.IsCheckedChanged += (_, _) => OnEdited();
        _qualityOrHigherCheck.IsCheckedChanged += (_, _) => OnEdited();
        _nameBox.TextChanged += (_, _) => OnEdited();
        _applyTimer.Tick += (_, _) => Apply();

        LoadForm();
    }

    // The objective, an option or the picked destination changed: the graph's route
    // marks need a refresh.
    public event EventHandler? Changed;

    // A destination or a step of the route was clicked (its zone id).
    public event EventHandler<string>? ZoneClicked;

    private RouteSettings Settings => _settingsService.Current.Route;

    // The route shown from a map: to the destination picked in the list, else to the
    // nearest one. Null without an objective, a known route or a map.
    public MapRoute? RouteFrom(string? zoneId)
    {
        var routes = zoneId is null ? null : _routeService.Get(zoneId)?.Routes;
        return routes?.FirstOrDefault(route => route.TargetId == _targetId) ?? routes?.FirstOrDefault();
    }

    // One line for the overlay: "→ Qiitun-Ataklim · 3 jumps · open 1h 12m". Null
    // without an objective, or while the first routes load.
    public string? SummaryFrom(string? zoneId, DateTime nowUtc)
    {
        if (zoneId is null || _routeService.Get(zoneId) is not { Loading: false } result)
        {
            return null;
        }

        if (RouteFrom(zoneId) is not { } route)
        {
            return result.Error is null ? $"No known way to {ObjectiveLabel().ToLowerInvariant()}" : null;
        }

        var name = _zoneCatalog.DisplayName(route.TargetId);
        return route.Hops == 0 ? $"You are in {name}" : $"→ {name} · {Jumps(route.Hops)} · {Validity(route, nowUtc)}";
    }

    // Redraws the destinations and the way there from `fromZoneId` (the map shown in
    // the graph). Called on every refresh; the rows are rebuilt only when they change.
    public void Update(string? fromZoneId, DateTime nowUtc)
    {
        var settings = Settings;
        var hasObjective = settings.Objective != RouteQuery.None;
        var result = fromZoneId is null ? null : _routeService.Get(fromZoneId);
        var routes = result?.Routes ?? Array.Empty<MapRoute>();
        var selected = RouteFrom(fromZoneId);

        // The settings are ahead of the route service for a moment after an edit.
        var complete = RouteQuery.Build(settings) is not null;
        var from = fromZoneId is null ? "" : _zoneCatalog.DisplayName(fromZoneId);
        if (!hasObjective)
        {
            _statusText.Text = "Pick what you are looking for to get the way there from the map shown in the graph.";
        }
        else if (!complete)
        {
            _statusText.Text = settings.Objective == RouteQuery.Name
                ? "Type at least 3 letters of the map's name."
                : "Tick at least one kind of safe zone.";
        }
        else if (fromZoneId is null)
        {
            _statusText.Text = "Change map once in Albion to know where you start.";
        }
        else if (result is null or { Loading: true })
        {
            _statusText.Text = "Looking for a way…";
        }
        else if (routes.Count == 0)
        {
            _statusText.Text = result.Error
                ?? $"No known way from {from}" + (settings.Reach ? $" within {Jumps(settings.MaxHops)}" : "") + " with the known exits and open portals.";
        }
        else
        {
            _statusText.Text = settings.Reach
                ? $"{routes.Count} map{(routes.Count == 1 ? "" : "s")} within {Jumps(settings.MaxHops)} of {from}"
                : $"From {from}, nearest first";
        }

        _routePanel.IsVisible = complete && routes.Count > 0;

        var signature = string.Join("|", routes.Select(route =>
                $"{route.TargetId}:{route.Hops}:{route.Dangerous}:{route.UnknownSize}:{TierText(route.TargetId)}"))
            + $"#{selected?.TargetId}#" + (selected is null ? "" : Validity(selected, nowUtc) + string.Join(",", selected.Steps.Select(step => StepText(step, nowUtc))))
            + $"#{settings.PartySize}";
        if (signature == _signature)
        {
            return;
        }

        _signature = signature;
        _destinationRows.Children.Clear();
        _stepRows.Children.Clear();
        foreach (var route in routes)
        {
            var targetId = route.TargetId;
            var row = ZoneRow(targetId, route.Hops == 0 ? "here" : Jumps(route.Hops), strong: route == selected);
            if (route == selected)
            {
                row.Background = SubtleSurfaceBrush;
            }

            row.Click += (_, _) =>
            {
                _targetId = targetId;
                Changed?.Invoke(this, EventArgs.Empty);
            };
            _destinationRows.Children.Add(row);
        }

        // One destination needs no list.
        _destinationScroll.IsVisible = routes.Count > 1;
        if (selected is null)
        {
            return;
        }

        _summaryText.Text = selected.Hops == 0
            ? $"You are in {_zoneCatalog.DisplayName(selected.TargetId)}."
            : $"{Jumps(selected.Hops)} · {Validity(selected, nowUtc)}" +
              (selected.Dangerous > 0 ? $" · {selected.Dangerous} red, black or road" : "");
        var warnings = new List<string>();
        if (selected.UnknownSize && settings.PartySize != 2)
        {
            warnings.Add("A portal on the way has no size set: it may be too small.");
        }

        if (selected.ExpiresAt is not null && !selected.ExpiresKnown)
        {
            warnings.Add("Times shown with ≤ are estimates: a portal may close sooner.");
        }

        _warningText.Text = string.Join(Environment.NewLine, warnings);
        _warningText.IsVisible = warnings.Count > 0;

        foreach (var step in selected.Steps)
        {
            if (step.Via is not null)
            {
                _stepRows.Children.Add(new TextBlock
                {
                    Text = "↓ " + StepText(step, nowUtc),
                    Foreground = MutedBrush,
                    FontSize = 12,
                    Margin = new Thickness(9, 0, 0, 0)
                });
            }

            var zoneId = step.ZoneId;
            var row = ZoneRow(zoneId, "", strong: false);
            row.Padding = new Thickness(8, 3);
            ToolTip.SetTip(row, "Show this map in the graph");
            row.Click += (_, _) => ZoneClicked?.Invoke(this, zoneId);
            _stepRows.Children.Add(row);
        }
    }

    private void LoadForm()
    {
        _loading = true;
        var settings = Settings;
        _objectiveCombo.SelectedIndex = Math.Max(0, Array.FindIndex(Objectives, objective => objective.Key == settings.Objective));
        foreach (var (kind, check) in _safeChecks)
        {
            check.IsChecked = settings.SafeKinds.Contains(kind);
        }

        _tierCombo.SelectedIndex = settings.Tier is >= LowestTier and <= HighestTier ? settings.Tier.Value - LowestTier + 1 : 0;
        _tierOrHigherCheck.IsChecked = settings.TierOrHigher;
        _qualityOrHigherCheck.IsChecked = settings.QualityOrHigher;
        _nameBox.Text = settings.Name;
        _preferCombo.SelectedIndex = settings.Prefer == "safest" ? 1 : 0;
        _partyCombo.SelectedIndex = Math.Max(0, Array.IndexOf(RouteQuery.PartySizes, settings.PartySize));
        _showCombo.SelectedIndex = settings.Reach ? 1 : 0;
        _hopsCombo.SelectedIndex = Math.Clamp(settings.MaxHops, 1, RouteQuery.MaxHops) - 1;
        ShowFields(settings.Objective, settings.Quality);
        _loading = false;
    }

    // Shows the fields the objective uses; the quality list is the black zones' or the roads'.
    private void ShowFields(string objective, string? quality)
    {
        var qualities = objective == RouteQuery.Black ? RouteQuery.BlackQualities : RouteQuery.RoadQualities;
        _qualityCombo.ItemsSource = qualities
            .Select(item => objective == RouteQuery.Black ? $"Q{item}" : char.ToUpperInvariant(item[0]) + item[1..])
            .Prepend("Any quality")
            .ToList();
        _qualityCombo.SelectedIndex = Array.IndexOf(qualities, quality) + 1;

        _safePanel.IsVisible = objective == RouteQuery.Safe;
        _filterPanel.IsVisible = objective is RouteQuery.Black or RouteQuery.Road;
        _tierOrHigherCheck.IsVisible = _tierCombo.SelectedIndex > 0 && _tierCombo.SelectedIndex + LowestTier - 1 < HighestTier;
        _qualityOrHigherCheck.IsVisible = objective == RouteQuery.Black && _qualityCombo.SelectedIndex is > 0 and < 6;
        _nameBox.IsVisible = objective == RouteQuery.Name;
        _optionsPanel.IsVisible = objective != RouteQuery.None;
        _hopsCombo.IsEnabled = _showCombo.SelectedIndex == 1;
    }

    // A field changed: the settings follow at once, the routes after a short pause
    // (so typing a name does not ask for a route on every letter).
    private void OnEdited()
    {
        if (_loading)
        {
            return;
        }

        var settings = Settings;
        var objective = Objectives[Math.Max(0, _objectiveCombo.SelectedIndex)].Key;
        var objectiveChanged = objective != settings.Objective;
        var qualities = objective == RouteQuery.Black ? RouteQuery.BlackQualities : RouteQuery.RoadQualities;

        settings.Objective = objective;
        settings.SafeKinds = RouteQuery.SafeKinds.Where(kind => _safeChecks[kind].IsChecked == true).ToList();
        settings.Tier = _tierCombo.SelectedIndex > 0 ? _tierCombo.SelectedIndex + LowestTier - 1 : null;
        settings.TierOrHigher = _tierOrHigherCheck.IsChecked == true;
        // A black zone's quality means nothing for a road, and the other way round.
        settings.Quality = !objectiveChanged && _qualityCombo.SelectedIndex > 0 ? qualities[_qualityCombo.SelectedIndex - 1] : null;
        settings.QualityOrHigher = _qualityOrHigherCheck.IsChecked == true;
        settings.Name = _nameBox.Text ?? "";
        settings.Prefer = _preferCombo.SelectedIndex == 1 ? "safest" : "shortest";
        settings.PartySize = RouteQuery.PartySizes[Math.Max(0, _partyCombo.SelectedIndex)];
        settings.Reach = _showCombo.SelectedIndex == 1;
        settings.MaxHops = Math.Max(0, _hopsCombo.SelectedIndex) + 1;

        _loading = true;
        ShowFields(objective, settings.Quality);
        _loading = false;

        _applyTimer.Stop();
        _applyTimer.Start();
    }

    private async void Apply()
    {
        _applyTimer.Stop();
        _targetId = null;
        _routeService.Invalidate();
        Changed?.Invoke(this, EventArgs.Empty);
        await _settingsService.SaveAsync(_settingsService.Current);
    }

    private string ObjectiveLabel()
    {
        var objective = Objectives.FirstOrDefault(item => item.Key == Settings.Objective);
        return Settings.Objective == RouteQuery.Name ? $"a map named \"{Settings.Name.Trim()}\"" : $"a {objective.Label}";
    }

    // A map as a clickable row: dot, name, tier (and quality), then `trailing`.
    private Button ZoneRow(string zoneId, string trailing, bool strong)
    {
        var zone = _zoneCatalog.Find(zoneId);
        var style = ZoneStyle(zone?.Color, zone?.Deep ?? false);
        var row = new Button
        {
            Content = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"),
                Children =
                {
                    Cell(new Ellipse { Width = 10, Height = 10, Fill = style.Fill, Stroke = style.Border, StrokeThickness = 1.5, VerticalAlignment = VerticalAlignment.Center }, 0, 0, new Thickness(0, 0, 10, 0)),
                    Cell(new TextBlock
                    {
                        Text = _zoneCatalog.DisplayName(zoneId),
                        Foreground = TextBrush,
                        FontWeight = strong ? FontWeight.SemiBold : FontWeight.Normal,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        VerticalAlignment = VerticalAlignment.Center
                    }, 0, 1),
                    Cell(new TextBlock { Text = TierText(zoneId), Foreground = MutedBrush, FontSize = 12, VerticalAlignment = VerticalAlignment.Center }, 0, 2, new Thickness(8, 0, 0, 0)),
                    Cell(new TextBlock
                    {
                        Text = trailing,
                        Foreground = TextBrush,
                        FontSize = 12,
                        MinWidth = trailing.Length > 0 ? 52 : 0,
                        TextAlignment = TextAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Center
                    }, 0, 3, new Thickness(8, 0, 0, 0))
                }
            }
        };
        row.Classes.Add("row");
        return row;
    }

    // "T8", or "T8 Q5" on black zones; from the web map (player edits included), else the game data.
    private string TierText(string zoneId)
    {
        var zone = _zoneCatalog.Find(zoneId);
        var contents = _portalSync.ContentsAnywhere(zoneId);
        var tier = contents?.Tier ?? zone?.Tier;
        var quality = contents?.Quality ?? zone?.Quality;
        var text = tier is null ? "" : $"T{tier}";
        return zone?.Color == "black" && quality is { Length: > 0 } ? $"{text} Q{quality}".Trim() : text;
    }

    // "portal 7 · 2h 05m" or "static exit".
    private static string StepText(RouteStep step, DateTime nowUtc)
    {
        if (step.Via is not { IsPortal: true } via)
        {
            return step.Via is null ? "" : "static exit";
        }

        return $"portal {PortalFormat.SizeLabel(via.Size)}" + (via.ExpiresAt is { } expiresAt ? $" · {TimeLeft(expiresAt, via.ExpiresKnown, nowUtc)}" : "");
    }

    private static string Validity(MapRoute route, DateTime nowUtc)
    {
        return route.ExpiresAt is { } expiresAt ? $"open {TimeLeft(expiresAt, route.ExpiresKnown, nowUtc)}" : "always open";
    }

    // Estimated closing times are an upper bound, shown as "≤ 21h".
    private static string TimeLeft(DateTime expiresAt, bool known, DateTime nowUtc)
    {
        var left = expiresAt.ToUniversalTime() - nowUtc;
        return known || left <= TimeSpan.Zero ? PortalFormat.Duration(left) : $"≤ {(int)Math.Ceiling(left.TotalHours)}h";
    }

    private static string Jumps(int count) => count == 1 ? "1 jump" : $"{count} jumps";

    private static ComboBox Combo(IEnumerable<string> items) => new()
    {
        ItemsSource = items.ToList(),
        HorizontalAlignment = HorizontalAlignment.Stretch
    };

    private static T Cell<T>(T control, int row, int column, Thickness? margin = null)
        where T : Control
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        if (margin.HasValue)
        {
            control.Margin = margin.Value;
        }

        return control;
    }
}
