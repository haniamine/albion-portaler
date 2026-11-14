using AlbionPortaler.Client.Models;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using static AlbionPortaler.Client.UI.Palette;

namespace AlbionPortaler.Client.UI;

// A map's dungeons, chests and large gathering spots as Albion Online icons, with a
// count badge when there is more than one.
public sealed class MapContentsStrip : StackPanel
{
    public static readonly IBrush BadgeBrush = Brush.Parse("#2563EB");

    // (group, key in MapContents, icon file, label), in display order.
    private static readonly (string Group, string Key, string Icon, string Label)[] Items =
    {
        ("dens", "*", "dungeon", "dungeon"),
        ("chests", "largeGold", "chest-large-gold", "large gold chest"),
        ("chests", "smallGold", "chest-small-gold", "small gold chest"),
        ("chests", "rare", "chest-rare", "rare chest"),
        ("chests", "common", "chest-common", "common chest"),
        ("gathering", "FIBER", "fiber", "fiber spot"),
        ("gathering", "HIDE", "hide", "hide spot"),
        ("gathering", "ORE", "ore", "ore spot"),
        ("gathering", "ROCK", "stone", "stone spot"),
        ("gathering", "WOOD", "wood", "wood spot")
    };

    private static readonly Dictionary<string, Bitmap?> Icons = new();
    private string _signature = "";

    public MapContentsStrip()
    {
        Orientation = Orientation.Horizontal;
        Spacing = 4;
        VerticalAlignment = VerticalAlignment.Center;
    }

    // Every icon with its label, in display order (the overlay settings list them).
    public static IReadOnlyList<(string Icon, string Label)> Kinds { get; } =
        Items.Select(item => (item.Icon, item.Label)).ToList();

    // What a map has, in display order; also drawn by ZoneGraphView.
    public static IReadOnlyList<(string Icon, int Count, string Label)> Entries(MapContents? contents)
    {
        return Items
            .Select(item => (item.Icon, Count: Count(contents, item.Group, item.Key), item.Label))
            .Where(entry => entry.Count > 0)
            .Select(entry => (entry.Icon, entry.Count, $"{entry.Count} {entry.Label}{(entry.Count > 1 ? "s" : "")}"))
            .ToList();
    }

    public void Update(MapContents? contents)
    {
        var entries = Entries(contents);
        var signature = string.Join(",", entries.Select(entry => $"{entry.Icon}:{entry.Count}"));
        if (signature == _signature)
        {
            return;
        }

        _signature = signature;
        Children.Clear();
        foreach (var (icon, count, label) in entries)
        {
            Children.Add(Tile(icon, count, label));
        }
    }

    private static int Count(MapContents? contents, string group, string key)
    {
        var values = group switch
        {
            "dens" => contents?.Dens,
            "chests" => contents?.Chests,
            _ => contents?.Gathering
        };
        if (values is null)
        {
            return 0;
        }

        return key == "*" ? values.Values.Sum() : values.GetValueOrDefault(key);
    }

    // One icon with its count badge; the map search lays them out in a WrapPanel.
    public static Control Tile(string icon, int count, string tooltip)
    {
        var grid = new Grid { Width = 34, Height = 26 };
        grid.Children.Add(new Border
        {
            Background = SubtleSurfaceBrush,
            BorderBrush = PanelBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Child = new Image { Source = LoadIcon(icon), Width = 30, Height = 21, Stretch = Stretch.Uniform }
        });

        if (count > 1)
        {
            grid.Children.Add(new Border
            {
                Background = BadgeBrush,
                CornerRadius = new CornerRadius(7),
                MinWidth = 14,
                Height = 14,
                Padding = new Thickness(3, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -5, -5, 0),
                Child = new TextBlock
                {
                    Text = count.ToString(),
                    FontSize = 10,
                    FontWeight = FontWeight.Bold,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            });
        }

        ToolTip.SetTip(grid, tooltip);
        return grid;
    }

    public static Bitmap? LoadIcon(string name)
    {
        if (!Icons.TryGetValue(name, out var bitmap))
        {
            using var stream = typeof(MapContentsStrip).Assembly.GetManifestResourceStream($"MapIcons.{name}.png");
            bitmap = stream is null ? null : new Bitmap(stream);
            Icons[name] = bitmap;
        }

        return bitmap;
    }
}
