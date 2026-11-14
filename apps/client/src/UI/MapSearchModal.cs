using AlbionPortaler.Client.Models;
using AlbionPortaler.Client.Services;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using static AlbionPortaler.Client.UI.Palette;

namespace AlbionPortaler.Client.UI;

// Map search over the main window: a large search box and, under it, the maps whose
// name has every word typed (MapSearch), each with its tier and contents icons.
public sealed class MapSearchModal : Grid
{
    private const int MaxResults = 60;
    private static readonly IBrush BackdropBrush = new SolidColorBrush(Color.FromArgb(0xC0, 0x03, 0x07, 0x10));
    private static readonly IBrush HighlightBrush = new SolidColorBrush(Color.FromArgb(0x55, 0x2D, 0xD4, 0xBF));
    private static readonly IBrush TierBrush = Brush.Parse("#FCD34D");
    private static readonly IBrush TierBackgroundBrush = new SolidColorBrush(Color.FromArgb(0x1A, 0xFB, 0xBF, 0x24));

    // Map types in legend order, for the type filter.
    private static readonly string[] TypeOrder = { "road", "road-hideout", "black", "red", "yellow", "blue", "city", "other" };

    private readonly Func<CancellationToken, Task<IReadOnlyList<MapContents>>> _loadMaps;
    private readonly Func<IReadOnlyList<MapContents>> _offlineMaps;
    private readonly TextBox _searchBox = new()
    {
        Watermark = "e.g. \"Cetitos Avixnum\" or \"ce av\"",
        FontSize = 20,
        MinHeight = 54,
        Padding = new Thickness(16, 13),
        VerticalContentAlignment = VerticalAlignment.Center
    };
    private readonly Button _typesButton = new()
    {
        VerticalAlignment = VerticalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Center,
        Margin = new Thickness(10, 0, 0, 0)
    };
    private readonly StackPanel _typesList = new() { Spacing = 2, MinWidth = 220 };
    private readonly HashSet<string> _hiddenTypes = new(StringComparer.Ordinal);
    private readonly TextBlock _statusText = new() { Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap };
    private readonly WrapPanel _results = new() { Orientation = Orientation.Horizontal };
    private readonly ScrollViewer _resultsScroller;
    private readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private IReadOnlyList<MapContents> _maps = Array.Empty<MapContents>();
    private string? _loadNote;
    private bool _loading;
    private CancellationTokenSource? _loadCancellation;

    public MapSearchModal(
        Func<CancellationToken, Task<IReadOnlyList<MapContents>>> loadMaps,
        Func<IReadOnlyList<MapContents>> offlineMaps)
    {
        _loadMaps = loadMaps;
        _offlineMaps = offlineMaps;
        IsVisible = false;
        Background = BackdropBrush;

        var closeButton = new Button
        {
            Content = "×",
            FontSize = 20,
            Width = 36,
            Height = 34,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        closeButton.Classes.Add("nav");
        ToolTip.SetTip(closeButton, "Close (Esc)");
        closeButton.Click += (_, _) => Close();

        var title = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(0, 0, 0, 14),
            Children =
            {
                new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        new TextBlock { Text = "Map search", FontSize = 24, FontWeight = FontWeight.Bold, Foreground = TextBrush },
                        new TextBlock
                        {
                            Text = "Every word must be in the map name, in any order: \"ce av\" finds Cetitos-Avixnum. Words can be regular expressions.",
                            Foreground = MutedBrush,
                            TextWrapping = TextWrapping.Wrap
                        }
                    }
                }
            }
        };
        Grid.SetColumn(closeButton, 1);
        closeButton.VerticalAlignment = VerticalAlignment.Top;
        title.Children.Add(closeButton);

        var searchCard = new Border
        {
            Background = SurfaceBrush,
            BorderBrush = PanelBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(18),
            Child = new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    new Grid
                    {
                        ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                        Children = { _searchBox, WithColumn(_typesButton, 1) }
                    },
                    _statusText
                }
            }
        };

        // Untick map types to leave them out of the results.
        _typesButton.Classes.Add("secondary");
        var typesFlyout = new Flyout { Content = _typesList, Placement = PlacementMode.BottomEdgeAlignedRight };
        typesFlyout.Opening += (_, _) => BuildTypesList();
        _typesButton.Flyout = typesFlyout;

        _resultsScroller = new ScrollViewer
        {
            Margin = new Thickness(0, 16, 0, 0),
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content = _results
        };

        var content = new DockPanel();
        DockPanel.SetDock(title, Dock.Top);
        DockPanel.SetDock(searchCard, Dock.Top);
        content.Children.Add(title);
        content.Children.Add(searchCard);
        content.Children.Add(_resultsScroller);

        Children.Add(new Border
        {
            MaxWidth = 1010,
            Margin = new Thickness(32, 28),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Background = BackgroundBrush,
            BorderBrush = PanelBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(24),
            BoxShadow = BoxShadows.Parse("0 12 48 0 #000000"),
            Child = content
        });

        // A click on the dimmed backdrop closes the search; clicks in the panel do not.
        PointerPressed += (_, e) =>
        {
            if (ReferenceEquals(e.Source, this))
            {
                Close();
            }
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        };
        _searchBox.TextChanged += (_, _) =>
        {
            _debounce.Stop();
            _debounce.Start();
        };
        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            Render();
        };
    }

    public void Open()
    {
        IsVisible = true;
        _searchBox.Focus();
        _searchBox.SelectAll();
        Render();
        _ = LoadAsync();
    }

    public void Close()
    {
        IsVisible = false;
        _loadCancellation?.Cancel();
    }

    // Maps reload at every opening, so player corrections show up; the previous list
    // stays usable meanwhile.
    private async Task LoadAsync()
    {
        _loadCancellation?.Cancel();
        var cancellation = _loadCancellation = new CancellationTokenSource();
        _loading = true;
        Render();
        try
        {
            _maps = await _loadMaps(cancellation.Token);
            _loadNote = null;
        }
        catch (Exception) when (cancellation.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception)
        {
            if (_maps.Count == 0 || _loadNote is not null)
            {
                _maps = _offlineMaps();
                _loadNote = $"Web app unreachable ({exception.Message}): game data only, without chests or gathering spots.";
            }
        }
        finally
        {
            if (ReferenceEquals(_loadCancellation, cancellation))
            {
                _loading = false;
            }
        }

        Render();
    }

    // Types present in the loaded maps.
    private List<string> Types()
    {
        return TypeOrder.Where(type => _maps.Any(map => map.Color == type)).ToList();
    }

    private void BuildTypesList()
    {
        var types = Types();
        _typesList.Children.Clear();
        foreach (var type in types)
        {
            var style = ZoneStyle(type);
            var check = new CheckBox
            {
                IsChecked = !_hiddenTypes.Contains(type),
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        new Ellipse { Width = 10, Height = 10, Fill = style.Fill, Stroke = style.Border, StrokeThickness = 1.5, VerticalAlignment = VerticalAlignment.Center },
                        new TextBlock { Text = style.Label, Foreground = TextBrush, VerticalAlignment = VerticalAlignment.Center }
                    }
                }
            };
            check.IsCheckedChanged += (_, _) =>
            {
                if (check.IsChecked == true)
                {
                    _hiddenTypes.Remove(type);
                }
                else
                {
                    _hiddenTypes.Add(type);
                }

                Render();
            };

            var only = new Button { Content = "only", FontSize = 11, Padding = new Thickness(8, 2), VerticalAlignment = VerticalAlignment.Center };
            only.Classes.Add("nav");
            ToolTip.SetTip(only, $"Show only {style.Label.ToLowerInvariant()}s");
            only.Click += (_, _) =>
            {
                _hiddenTypes.Clear();
                _hiddenTypes.UnionWith(types.Where(other => other != type));
                BuildTypesList();
                Render();
            };

            _typesList.Children.Add(new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                Children = { check, WithColumn(only, 1) }
            });
        }

        var showAll = new Button { Content = "Show all types", HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 6, 0, 0) };
        showAll.Classes.Add("nav");
        showAll.Click += (_, _) =>
        {
            _hiddenTypes.Clear();
            BuildTypesList();
            Render();
        };
        _typesList.Children.Add(showAll);
    }

    private void Render()
    {
        var types = Types();
        var shown = types.Count(type => !_hiddenTypes.Contains(type));
        _typesButton.Content = shown == types.Count ? "All types  ▾" : $"{shown} of {types.Count} types  ▾";
        _typesButton.Foreground = shown == types.Count ? TextBrush : PrimaryBrush;
        _typesButton.IsVisible = types.Count > 1;

        var maps = _maps.Where(map => !_hiddenTypes.Contains(map.Color)).ToList();
        var terms = MapSearch.Terms(_searchBox.Text);
        var results = terms is null ? null : MapSearch.Search(maps, map => map.Name, _searchBox.Text);

        _statusText.Text = string.Join(" ", new[]
        {
            _maps.Count == 0 && _loading ? "Loading maps…"
                : maps.Count == 0 ? "Every map type is unticked: pick at least one on the right."
                : results is null ? $"Type at least {MapSearch.MinQueryLetters} letters to search {maps.Count} maps."
                : results.Count == 0 ? (_hiddenTypes.Count > 0 ? "No map of the ticked types has all these words in its name." : "No map has all these words in its name.")
                : results.Count > MaxResults ? $"{results.Count} maps, showing the first {MaxResults}: add a word to narrow it down."
                : results.Count == 1 ? "1 map" : $"{results.Count} maps",
            _loadNote
        }.OfType<string>());
        _statusText.Foreground = _loadNote is null ? MutedBrush : WarningBrush;

        _results.Children.Clear();
        if (results is null || terms is null)
        {
            return;
        }

        foreach (var map in results.Take(MaxResults))
        {
            _results.Children.Add(Card(map, terms));
        }

        _resultsScroller.Offset = default;
    }

    private static T WithColumn<T>(T control, int column)
        where T : Control
    {
        Grid.SetColumn(control, column);
        return control;
    }

    private static Control Card(MapContents map, IReadOnlyList<System.Text.RegularExpressions.Regex> terms)
    {
        var style = ZoneStyle(map.Color, map.Deep);

        var name = new TextBlock
        {
            FontSize = 17,
            FontWeight = FontWeight.SemiBold,
            Foreground = TextBrush,
            TextWrapping = TextWrapping.Wrap
        };
        foreach (var (text, hit) in MapSearch.HighlightParts(map.Name, terms))
        {
            name.Inlines!.Add(hit ? new Run(text) { Background = HighlightBrush } : new Run(text));
        }

        var header = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            Children =
            {
                new Ellipse
                {
                    Width = 11,
                    Height = 11,
                    Fill = style.Fill,
                    Stroke = style.Border,
                    StrokeThickness = 1.5,
                    Margin = new Thickness(0, 7, 9, 0),
                    VerticalAlignment = VerticalAlignment.Top
                }
            }
        };
        Grid.SetColumn(name, 1);
        header.Children.Add(name);

        // Black zones have a quality Q1 to Q6 ("Q?" when it is not known); passages have none.
        var hasQuality = map.Color == "black" && map.Type.StartsWith("OPENPVP_BLACK", StringComparison.Ordinal);
        var badges = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top };
        foreach (var text in new[] { map.Tier is { } tier ? $"T{tier}" : null, hasQuality ? $"Q{map.Quality ?? "?"}" : null }.OfType<string>())
        {
            badges.Children.Add(new Border
            {
                BorderBrush = TierBrush,
                BorderThickness = new Thickness(1),
                Background = TierBackgroundBrush,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(7, 2),
                Child = new TextBlock { Text = text, FontWeight = FontWeight.Bold, Foreground = TierBrush }
            });
        }

        Grid.SetColumn(badges, 2);
        header.Children.Add(badges);

        var kind = map.Color.StartsWith("road", StringComparison.Ordinal) && !string.IsNullOrEmpty(map.Quality) && !map.Deep
            ? $"{style.Label} · {map.Quality}"
            : style.Label;

        var icons = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (var (icon, count, label) in MapContentsStrip.Entries(map))
        {
            var tile = MapContentsStrip.Tile(icon, count, label);
            tile.Margin = new Thickness(0, 6, 8, 0);
            icons.Children.Add(tile);
        }

        return new Border
        {
            Width = 302,
            MinHeight = 118,
            Margin = new Thickness(0, 0, 12, 12),
            Background = SurfaceBrush,
            BorderBrush = PanelBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 12),
            Child = new StackPanel
            {
                Spacing = 2,
                Children =
                {
                    header,
                    new TextBlock { Text = kind, Foreground = MutedBrush, Margin = new Thickness(20, 0, 0, 0) },
                    icons
                }
            }
        };
    }
}
