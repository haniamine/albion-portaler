using AlbionPortaler.Client.Models;
using AlbionPortaler.Client.Services;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using static AlbionPortaler.Client.UI.Palette;

namespace AlbionPortaler.Client.UI;

// The Profile page: the signed-in player, their scan statistics (from the web app,
// GET api/profile) and the sign-out button. Reloads each time it is shown.
public sealed class ProfilePage : ScrollViewer
{
    private static readonly Dictionary<string, string> KindLabels = new()
    {
        ["walk"] = "Walked through",
        ["tooltip"] = "Tooltip read",
        ["minimap"] = "Minimap count"
    };

    private readonly AccountService _accountService;
    private readonly ZoneCatalog _zoneCatalog;

    private readonly Border _avatar = new() { Width = 64, Height = 64, CornerRadius = new CornerRadius(32) };
    private readonly TextBlock _avatarText = new()
    {
        FontSize = 24,
        FontWeight = FontWeight.SemiBold,
        Foreground = OnPrimaryBrush,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly TextBlock _usernameText = new() { FontSize = 24, FontWeight = FontWeight.Bold, Foreground = TextBrush, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _memberSinceText = Muted();
    private readonly WrapPanel _characters = new() { Margin = new Thickness(0, 4, 0, 0) };
    private readonly TextBlock _totalText = StatValue();
    private readonly TextBlock _walkText = StatValue();
    private readonly TextBlock _tooltipText = StatValue();
    private readonly TextBlock _mapsText = StatValue();
    private readonly TextBlock _lastScanText = Muted();
    private readonly StackPanel _scanRows = new() { Spacing = 0 };
    private readonly TextBlock _statusText = Muted();
    private readonly Button _refreshButton = new() { Content = "Refresh" };
    private readonly Button _openWebButton = new() { Content = "Open on the web" };
    private readonly Button _signOutButton = new() { Content = "Sign out" };
    private readonly StackPanel _headerButtons = new() { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
    private readonly UniformGrid _stats = new() { Columns = 4 };
    private CancellationTokenSource? _loading;
    private bool? _narrow;

    public ProfilePage(AccountService accountService, ZoneCatalog zoneCatalog, Action openOnWeb, Func<Task> signOut)
    {
        _accountService = accountService;
        _zoneCatalog = zoneCatalog;
        foreach (var button in new[] { _refreshButton, _openWebButton, _signOutButton })
        {
            button.Classes.Add("secondary");
        }

        _signOutButton.Foreground = DangerBrush;
        _refreshButton.Click += (_, _) => Refresh();
        _openWebButton.Click += (_, _) => openOnWeb();
        _signOutButton.Click += async (_, _) =>
        {
            _signOutButton.IsEnabled = false;
            try
            {
                await signOut();
            }
            finally
            {
                _signOutButton.IsEnabled = true;
            }
        };

        _avatar.Child = _avatarText;
        _headerButtons.Children.AddRange(new Control[] { _refreshButton, _openWebButton, _signOutButton });
        var header = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            Children =
            {
                _avatar,
                Column(new StackPanel
                {
                    Spacing = 2,
                    Margin = new Thickness(16, 0, 16, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Children = { _usernameText, _memberSinceText, _characters }
                }, 1),
                _headerButtons
            }
        };

        _stats.Children.AddRange(new[]
        {
            Stat("Total scans", _totalText),
            Stat("Portals walked", _walkText),
            Stat("Tooltips read", _tooltipText),
            Stat("Maps scanned", _mapsText)
        });
        var stats = _stats;

        var comingSoon = new Border
        {
            Background = SubtleSurfaceBrush,
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = "Coming soon", FontSize = 11, Foreground = MutedBrush }
        };

        Content = new Border
        {
            Padding = new Thickness(24, 0, 24, 24),
            Child = new StackPanel
            {
                Spacing = 14,
                Children =
                {
                    Card(header),
                    Card(new StackPanel { Spacing = 12, Children = { Label("Scans"), stats, _lastScanText } }),
                    Card(new StackPanel
                    {
                        Spacing = 8,
                        Children =
                        {
                            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Label("Level and XP"), comingSoon } },
                            Muted("Every portal you map will earn XP and a place on the leaderboard.")
                        }
                    }),
                    Card(new StackPanel { Spacing = 8, Children = { Label("Recent scans"), _scanRows } }),
                    _statusText
                }
            }
        };
    }

    // The cards fill the page; on a narrow page the buttons go under the name and the
    // statistics take two rows.
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var narrow = e.NewSize.Width < 820;
        if (_narrow == narrow)
        {
            return;
        }

        _narrow = narrow;
        Grid.SetRow(_headerButtons, narrow ? 1 : 0);
        Grid.SetColumn(_headerButtons, narrow ? 1 : 2);
        _headerButtons.Margin = narrow ? new Thickness(16, 12, 0, 0) : new Thickness(0);
        _headerButtons.HorizontalAlignment = narrow ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        _stats.Columns = narrow ? 2 : 4;
        foreach (var stat in _stats.Children)
        {
            stat.Margin = narrow ? new Thickness(0, 0, 0, 12) : new Thickness(0);
        }
    }

    // Loads the profile again; the previous one stays shown meanwhile.
    public async void Refresh()
    {
        var username = _accountService.Username;
        if (username is null)
        {
            return;
        }

        ShowUser(username, null);
        _loading?.Cancel();
        var loading = _loading = new CancellationTokenSource();
        _refreshButton.IsEnabled = false;
        _statusText.Text = "Loading…";
        _statusText.Foreground = MutedBrush;
        try
        {
            var profile = await _accountService.GetProfileAsync(loading.Token);
            if (loading.IsCancellationRequested)
            {
                return;
            }

            Show(profile);
            _statusText.Text = "";
        }
        catch (Exception exception) when (exception is ApiClientException or OperationCanceledException)
        {
            if (!loading.IsCancellationRequested)
            {
                _statusText.Text = $"Could not load your statistics: {exception.Message}";
                _statusText.Foreground = DangerBrush;
            }
        }
        finally
        {
            if (_loading == loading)
            {
                _refreshButton.IsEnabled = true;
            }
        }
    }

    private void ShowUser(string username, DateTime? createdAt)
    {
        _usernameText.Text = username;
        _avatarText.Text = Initials(username);
        _avatar.Background = new SolidColorBrush(new HslColor(1, Hue(username), 0.7, 0.65).ToRgb());
        if (createdAt is not null)
        {
            _memberSinceText.Text = $"Member since {createdAt.Value.ToLocalTime():yyyy-MM-dd}";
        }
    }

    private void Show(AccountProfile profile)
    {
        ShowUser(profile.User.Username, profile.User.CreatedAt);
        _characters.Children.Clear();
        foreach (var character in profile.Stats.Characters)
        {
            _characters.Children.Add(new Border
            {
                BorderBrush = PanelBorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 1),
                Margin = new Thickness(0, 0, 6, 4),
                Child = new TextBlock { Text = character, FontSize = 12, Foreground = TextBrush }
            });
        }

        var stats = profile.Stats;
        _totalText.Text = stats.Total.ToString("N0");
        _walkText.Text = stats.Walk.ToString("N0");
        _tooltipText.Text = stats.Tooltip.ToString("N0");
        _mapsText.Text = stats.Maps.ToString("N0");
        var now = DateTime.UtcNow;
        _lastScanText.Text = stats.LastScanAt is { } last
            ? $"Last scan {FormatAgo(last, now)}."
            : "No scan yet: start the Map Scanner and change map in Albion.";

        _scanRows.Children.Clear();
        if (profile.RecentScans.Count == 0)
        {
            _scanRows.Children.Add(Muted("Nothing scanned yet."));
            return;
        }

        _scanRows.Children.Add(ScanRow("When", "Scan", "Map", "Character", header: true));
        foreach (var scan in profile.RecentScans)
        {
            var map = _zoneCatalog.DisplayName(scan.MapId);
            if (scan.ToMapId is not null)
            {
                map += $" → {_zoneCatalog.DisplayName(scan.ToMapId)}";
            }

            if (scan.PortalCount is { } count)
            {
                map += $" · {count} portal{(count == 1 ? "" : "s")}";
            }

            _scanRows.Children.Add(ScanRow(
                FormatAgo(scan.ObservedAt, now),
                KindLabels.GetValueOrDefault(scan.Kind, scan.Kind),
                map,
                scan.Character ?? "—",
                header: false));
        }
    }

    private static Control ScanRow(string when, string kind, string map, string character, bool header)
    {
        TextBlock Cell(string text, int column, IBrush brush) => Column(new TextBlock
        {
            Text = text,
            Foreground = brush,
            FontSize = 13,
            FontWeight = header ? FontWeight.SemiBold : FontWeight.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 12, 0)
        }, column);

        return new Border
        {
            BorderBrush = PanelBorderBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 7),
            Child = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("90,130,*,150"),
                Children =
                {
                    Cell(when, 0, MutedBrush),
                    Cell(kind, 1, header ? MutedBrush : TextBrush),
                    Cell(map, 2, header ? MutedBrush : TextBrush),
                    Cell(character, 3, MutedBrush)
                }
            }
        };
    }

    // Same as the web app (lib/format.ts formatAgo).
    public static string FormatAgo(DateTime timeUtc, DateTime nowUtc)
    {
        var minutes = (int)Math.Floor((nowUtc - timeUtc.ToUniversalTime()).TotalMinutes);
        return minutes switch
        {
            < 1 => "just now",
            < 60 => $"{minutes}m ago",
            < 48 * 60 => $"{minutes / 60}h ago",
            _ => $"{minutes / (24 * 60)}d ago"
        };
    }

    // Same as the web app's avatar (lib/account-rules.ts initials, components/Avatar.tsx hue),
    // so a player has the same circle on the site and in the client.
    public static string Initials(string username)
    {
        var parts = username.Split(new[] { '_', '-', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var letters = parts.Length >= 2 ? $"{parts[0][0]}{parts[1][0]}" : username[..Math.Min(2, username.Length)];
        return letters.ToUpperInvariant();
    }

    public static int Hue(string username)
    {
        var hash = 0;
        foreach (var character in username.ToLowerInvariant())
        {
            hash = (hash * 31 + character) % 360;
        }

        return hash;
    }

    private static Control Stat(string label, TextBlock value)
    {
        return new StackPanel { Spacing = 2, Children = { value, Muted(label) } };
    }

    private static TextBlock StatValue() => new() { Text = "—", FontSize = 26, FontWeight = FontWeight.Bold, Foreground = TextBrush };

    private static TextBlock Muted(string text = "") => new() { Text = text, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap };

    private static TextBlock Label(string text) => new()
    {
        Text = text.ToUpperInvariant(),
        FontSize = 11,
        FontWeight = FontWeight.SemiBold,
        Foreground = MutedBrush,
        LetterSpacing = 0.8,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static Border Card(Control content) => new()
    {
        Background = SurfaceBrush,
        BorderBrush = PanelBorderBrush,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(16),
        Child = content
    };

    private static T Column<T>(T control, int column) where T : Control
    {
        Grid.SetColumn(control, column);
        return control;
    }
}
