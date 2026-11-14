using AlbionPortaler.Client.Models;
using AlbionPortaler.Client.Services;
using AlbionPortaler.Client.Services.Tooltips;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using static AlbionPortaler.Client.UI.Palette;

namespace AlbionPortaler.Client.UI;

// The overlay buttons of the "Maps you can reach" card, the overlay settings panel,
// the overlay window and its show/hide shortcut.
public sealed class OverlayController : IDisposable
{
    private const string LayersIcon = "M12,16L19.36,10.27L21,9L12,2L3,9L4.63,10.27M12,18.54L4.62,12.81L3,14.07L12,21.07L21,14.07L19.37,12.8L12,18.54Z";
    private const string CogIcon =
        "M12,15.5A3.5,3.5 0 0,1 8.5,12A3.5,3.5 0 0,1 12,8.5A3.5,3.5 0 0,1 15.5,12A3.5,3.5 0 0,1 12,15.5M19.43,12.97C19.47,12.65 19.5,12.33 19.5,12" +
        "C19.5,11.67 19.47,11.34 19.43,11L21.54,9.37C21.73,9.22 21.78,8.95 21.66,8.73L19.66,5.27C19.54,5.05 19.27,4.96 19.05,5.05L16.56,6.05" +
        "C16.04,5.66 15.5,5.32 14.87,5.07L14.5,2.42C14.46,2.18 14.25,2 14,2H10C9.75,2 9.54,2.18 9.5,2.42L9.13,5.07C8.5,5.32 7.96,5.66 7.44,6.05" +
        "L4.95,5.05C4.73,4.96 4.46,5.05 4.34,5.27L2.34,8.73C2.21,8.95 2.27,9.22 2.46,9.37L4.57,11C4.53,11.34 4.5,11.67 4.5,12C4.5,12.33 4.53,12.65 4.57,12.97" +
        "L2.46,14.63C2.27,14.78 2.21,15.05 2.34,15.27L4.34,18.73C4.46,18.95 4.73,19.03 4.95,18.95L7.44,17.94C7.96,18.34 8.5,18.68 9.13,18.93L9.5,21.58" +
        "C9.54,21.82 9.75,22 10,22H14C14.25,22 14.46,21.82 14.5,21.58L14.87,18.93C15.5,18.67 16.04,18.34 16.56,17.94L19.05,18.95C19.27,19.03 19.54,18.95 19.66,18.73" +
        "L21.66,15.27C21.78,15.05 21.73,14.78 21.54,14.63L19.43,12.97Z";
    private const int ScreenMargin = 16;

    private readonly SettingsService _settingsService;
    private readonly LogService _logService;
    private readonly Window _owner;
    private readonly DispatcherTimer _visibilityTimer;
    private readonly DispatcherTimer _saveTimer;
    private readonly Ellipse _toggleDot = new() { Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _toggleButton = new();
    private readonly Button _settingsButton = new();
    private readonly Slider _opacitySlider = PercentSlider(20);
    private readonly Slider _backgroundSlider = PercentSlider(0);
    private readonly TextBlock _opacityValue = ValueText();
    private readonly TextBlock _backgroundValue = ValueText();
    private readonly Button _editButton = new() { Content = "Move and resize" };
    private readonly Button _hotkeyButton = new() { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
    private readonly CheckBox _onlyOverAlbionCheckBox = new() { Content = "Only show it over Albion and this client" };
    private readonly CheckBox _visibleInCapturesCheckBox = new() { Content = "Show it in screen captures and streams" };
    private readonly TextBlock _capturesHint = new()
    {
        Text = "For OBS or Discord, share the whole screen, not the Albion window. The portal readers ignore what the overlay covers: keep it off the minimap.",
        Foreground = MutedBrush,
        FontSize = 11,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(28, -8, 0, 0)
    };
    private readonly CheckBox _portalCountCheckBox = new() { Content = "Known portal count after each map name, e.g. \"Qiitun (3)\"" };

    // Details and contents icons the overlay can leave out (OverlaySettings.Hidden).
    private static readonly (string Key, string Label)[] DetailItems =
    {
        (nameof(GraphDetailKind.Tier), "Tier"),
        (nameof(GraphDetailKind.Quality), "Quality"),
        (nameof(GraphDetailKind.Slots), "Slots"),
        (nameof(GraphDetailKind.TimeLeft), "Time left"),
        (ZoneGraphView.RouteKey, "Route")
    };
    private readonly Dictionary<string, CheckBox> _shownCheckBoxes = new();
    private readonly TextBlock _statusText = new() { Foreground = MutedBrush, FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private OverlayWindow? _window;
    private GlobalHotkey? _hotkey;
    private GraphModel? _model;
    private bool _hidden = true;
    private bool _editing;
    private bool _capturingHotkey;

    public OverlayController(SettingsService settingsService, LogService logService, Window owner)
    {
        _settingsService = settingsService;
        _logService = logService;
        _owner = owner;

        _toggleButton.Classes.Add("secondary");
        _toggleButton.Padding = new Thickness(9, 4);
        _toggleButton.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { Icon(LayersIcon), new TextBlock { Text = "Overlay", FontSize = 12 }, _toggleDot }
        };
        _toggleButton.Click += (_, _) =>
        {
            if (Settings.Enabled && _hidden)
            {
                ToggleHidden();
            }
            else
            {
                SetEnabled(!Settings.Enabled);
            }
        };

        _settingsButton.Classes.Add("secondary");
        _settingsButton.Padding = new Thickness(6, 4);
        _settingsButton.Content = Icon(CogIcon);
        ToolTip.SetTip(_settingsButton, "Map and overlay settings");
        _settingsButton.Flyout = new Flyout { Content = BuildPanel(), Placement = PlacementMode.BottomEdgeAlignedRight };

        Buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _toggleButton, _settingsButton }
        };

        _visibilityTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _visibilityTimer.Tick += (_, _) => UpdateVisibility();
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _saveTimer.Tick += async (_, _) =>
        {
            _saveTimer.Stop();
            await _settingsService.SaveAsync(_settingsService.Current);
        };

        RegisterHotkey();
        if (Settings.Enabled)
        {
            EnsureWindow();
            _visibilityTimer.Start();
        }
        UpdateToggle();
    }

    // The overlay toggle and settings buttons, for the top-right of the graph card.
    public Control Buttons { get; }

    // A setting of the main window's graph changed (ClientSettings.ShowKnownPortalCount).
    public event EventHandler? MapOptionsChanged;

    private OverlaySettings Settings => _settingsService.Current.Overlay;

    public void SetModel(GraphModel? model)
    {
        _model = model;
        _window?.SetModel(model);
    }

    public void Dispose()
    {
        _visibilityTimer.Stop();
        _hotkey?.Dispose();
        _hotkey = null;
        _window?.Close();
        _window = null;
        if (_saveTimer.IsEnabled)
        {
            _saveTimer.Stop();
            _settingsService.SaveAsync(_settingsService.Current).GetAwaiter().GetResult();
        }
    }

    private void SetEnabled(bool enabled)
    {
        Settings.Enabled = enabled;
        _hidden = false;
        if (enabled)
        {
            EnsureWindow();
            _visibilityTimer.Start();
        }
        else
        {
            SetEditing(false);
            _visibilityTimer.Stop();
            _window?.Hide();
        }

        UpdateToggle();
        UpdateVisibility();
        ScheduleSave();
    }

    private void EnsureWindow()
    {
        if (_window is not null)
        {
            return;
        }

        _window = new OverlayWindow { Width = Settings.Width, Height = Settings.Height };
        _window.ApplyLook(Settings.Opacity, Settings.BackgroundOpacity);
        _window.SetModel(_model);
        _window.SetHidden(Settings.Hidden);
        _window.SetVisibleInCaptures(Settings.VisibleInCaptures);
        _window.Position = Settings.X is { } x && Settings.Y is { } y ? new PixelPoint(x, y) : PresetPosition(2, 1);
        _window.EditingFinished += (_, _) => SetEditing(false);
        _window.ResizedByUser += (_, _) =>
        {
            Settings.Width = _window.Width;
            Settings.Height = _window.Height;
            ScheduleSave();
        };
        _window.PositionChanged += (_, e) =>
        {
            if (_editing)
            {
                SavePosition(e.Point);
            }
        };
    }

    private void UpdateVisibility()
    {
        if (_window is null)
        {
            return;
        }

        var show = Settings.Enabled && !_hidden &&
            (_editing || !Settings.OnlyOverAlbion || _owner.IsActive || ScreenCapture.IsAlbionInFront());
        if (show && !_window.IsVisible)
        {
            _window.Show();
        }
        else if (!show && _window.IsVisible)
        {
            _window.Hide();
        }
    }

    private void ToggleHidden()
    {
        if (!Settings.Enabled)
        {
            SetEnabled(true);
            return;
        }

        _hidden = !_hidden;
        if (_hidden)
        {
            SetEditing(false);
        }

        UpdateToggle();
        UpdateVisibility();
    }

    private void SetEditing(bool editing)
    {
        if (editing && !Settings.Enabled)
        {
            SetEnabled(true);
        }

        _editing = editing;
        if (editing)
        {
            _hidden = false;
        }

        _window?.SetEditing(editing);
        _editButton.Content = editing ? "Done" : "Move and resize";
        _editButton.Classes.Set("primary", editing);
        _editButton.Classes.Set("secondary", !editing);
        UpdateVisibility();
    }

    private void RegisterHotkey()
    {
        _hotkey?.Dispose();
        _hotkey = GlobalHotkey.Register(Settings.Hotkey, () => Dispatcher.UIThread.Post(ToggleHidden));
        if (_hotkey is null)
        {
            ShowStatus($"{Settings.Hotkey} is already used by another app; pick another shortcut.", DangerBrush);
            _logService.Warning($"Could not register the overlay shortcut {Settings.Hotkey}.");
        }
    }

    private void UpdateToggle()
    {
        var shown = Settings.Enabled && !_hidden;
        _toggleDot.Fill = !Settings.Enabled ? MutedBrush : shown ? SuccessBrush : WarningBrush;
        ToolTip.SetTip(_toggleButton, !Settings.Enabled
            ? $"Show this graph over Albion · {Settings.Hotkey} also shows it"
            : shown
                ? $"Overlay on · {Settings.Hotkey} hides it · click to turn it off"
                : $"Overlay hidden · {Settings.Hotkey} shows it · click to show it");
    }

    private Control BuildPanel()
    {
        var shownDetails = ShownItems(DetailItems.Select(item => (item.Key, (object)item.Label, item.Label)), double.NaN);
        var shownIcons = ShownItems(MapContentsStrip.Kinds.Select(kind => (kind.Icon, (object)new Image
        {
            Source = MapContentsStrip.LoadIcon(kind.Icon),
            Width = 24,
            Height = 17
        }, kind.Label)), 58);
        LoadPanel();
        _opacitySlider.ValueChanged += (_, e) =>
        {
            Settings.Opacity = e.NewValue / 100;
            OnLookChanged();
        };
        _backgroundSlider.ValueChanged += (_, e) =>
        {
            Settings.BackgroundOpacity = e.NewValue / 100;
            OnLookChanged();
        };
        foreach (var (key, checkBox) in _shownCheckBoxes)
        {
            checkBox.IsCheckedChanged += (_, _) => SetShown(key, checkBox.IsChecked == true);
        }

        _portalCountCheckBox.IsCheckedChanged += (_, _) =>
        {
            var shown = _portalCountCheckBox.IsChecked == true;
            if (_settingsService.Current.ShowKnownPortalCount != shown)
            {
                _settingsService.Current.ShowKnownPortalCount = shown;
                MapOptionsChanged?.Invoke(this, EventArgs.Empty);
                ScheduleSave();
            }
        };
        _onlyOverAlbionCheckBox.IsCheckedChanged += (_, _) =>
        {
            Settings.OnlyOverAlbion = _onlyOverAlbionCheckBox.IsChecked == true;
            UpdateVisibility();
            ScheduleSave();
        };
        _visibleInCapturesCheckBox.IsCheckedChanged += (_, _) =>
        {
            Settings.VisibleInCaptures = _visibleInCapturesCheckBox.IsChecked == true;
            _capturesHint.IsVisible = Settings.VisibleInCaptures;
            _window?.SetVisibleInCaptures(Settings.VisibleInCaptures);
            ScheduleSave();
        };
        _editButton.Classes.Add("secondary");
        _editButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        _editButton.HorizontalContentAlignment = HorizontalAlignment.Center;
        _editButton.Click += (_, _) => SetEditing(!_editing);
        _hotkeyButton.Classes.Add("secondary");
        _hotkeyButton.Click += (_, _) => StartHotkeyCapture();
        _hotkeyButton.KeyDown += OnHotkeyKeyDown;
        _hotkeyButton.LostFocus += (_, _) => StopHotkeyCapture();

        var positions = new UniformGrid { Rows = 3, Columns = 3, Width = 84, Height = 60, HorizontalAlignment = HorizontalAlignment.Left };
        for (var row = 0; row < 3; row++)
        {
            for (var column = 0; column < 3; column++)
            {
                var (presetColumn, presetRow) = (column, row);
                var cell = new Button
                {
                    Margin = new Thickness(2),
                    Padding = new Thickness(0),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch
                };
                cell.Classes.Add("secondary");
                ToolTip.SetTip(cell, PresetName(column, row));
                cell.Click += (_, _) => MoveToPreset(presetColumn, presetRow);
                positions.Children.Add(cell);
            }
        }

        return new StackPanel
        {
            Width = 320,
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = "MAP IN THIS WINDOW", FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = MutedBrush, LetterSpacing = 0.8 },
                _portalCountCheckBox,
                new TextBlock { Text = "OVERLAY", FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = MutedBrush, LetterSpacing = 0.8 },
                Row("Opacity", new DockPanel { Children = { Docked(_opacityValue, Dock.Right), _opacitySlider } }),
                Row("Background", new DockPanel { Children = { Docked(_backgroundValue, Dock.Right), _backgroundSlider } }),
                Row("Position", new StackPanel
                {
                    Spacing = 8,
                    Children = { positions, _editButton }
                }),
                Row("Show / hide", _hotkeyButton),
                _onlyOverAlbionCheckBox,
                _visibleInCapturesCheckBox,
                _capturesHint,
                new TextBlock { Text = "SHOW ON THE OVERLAY", FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = MutedBrush, LetterSpacing = 0.8 },
                shownDetails,
                shownIcons,
                _statusText,
                new TextBlock
                {
                    Text = "Clicks go through the overlay to the game. Albion must run windowed or in borderless fullscreen, not exclusive fullscreen.",
                    Foreground = MutedBrush,
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap
                }
            }
        };
    }

    private void LoadPanel()
    {
        _opacitySlider.Value = Math.Round(Settings.Opacity * 100);
        _backgroundSlider.Value = Math.Round(Settings.BackgroundOpacity * 100);
        _onlyOverAlbionCheckBox.IsChecked = Settings.OnlyOverAlbion;
        _visibleInCapturesCheckBox.IsChecked = Settings.VisibleInCaptures;
        _capturesHint.IsVisible = Settings.VisibleInCaptures;
        _portalCountCheckBox.IsChecked = _settingsService.Current.ShowKnownPortalCount;
        _hotkeyButton.Content = Settings.Hotkey;
        foreach (var (key, checkBox) in _shownCheckBoxes)
        {
            checkBox.IsChecked = !Settings.Hidden.Contains(key);
        }
        ShowStatus("", MutedBrush);
        _opacityValue.Text = $"{_opacitySlider.Value:0}%";
        _backgroundValue.Text = $"{_backgroundSlider.Value:0}%";
    }

    private void OnLookChanged()
    {
        _opacityValue.Text = $"{_opacitySlider.Value:0}%";
        _backgroundValue.Text = $"{_backgroundSlider.Value:0}%";
        _window?.ApplyLook(Settings.Opacity, Settings.BackgroundOpacity);
        ScheduleSave();
    }

    private void StartHotkeyCapture()
    {
        // The current shortcut is released so pressing it again reaches this button.
        _capturingHotkey = true;
        _hotkey?.Dispose();
        _hotkey = null;
        _hotkeyButton.Content = "Press a shortcut… (Esc cancels)";
        ShowStatus("", MutedBrush);
    }

    private void StopHotkeyCapture()
    {
        if (!_capturingHotkey)
        {
            return;
        }

        _capturingHotkey = false;
        _hotkeyButton.Content = Settings.Hotkey;
        RegisterHotkey();
    }

    private void OnHotkeyKeyDown(object? sender, KeyEventArgs e)
    {
        if (!_capturingHotkey || e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
                Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            return;
        }

        e.Handled = true;
        if (e.Key == Key.Escape)
        {
            StopHotkeyCapture();
            return;
        }

        var name = e.Key switch
        {
            >= Key.D0 and <= Key.D9 => ((int)(e.Key - Key.D0)).ToString(),
            Key.PageUp => "PageUp",
            Key.PageDown => "PageDown",
            _ => e.Key.ToString()
        };
        var parts = new List<string>();
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) parts.Add("Ctrl");
        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
        if (e.KeyModifiers.HasFlag(KeyModifiers.Meta)) parts.Add("Win");
        parts.Add(name);
        var hotkey = string.Join("+", parts);

        if (!GlobalHotkey.IsKeyName(name) || !GlobalHotkey.TryParse(hotkey, out _, out _))
        {
            ShowStatus($"{hotkey} can't be used. Use a letter or digit with Ctrl or Alt, or a key like F9.", DangerBrush);
            return;
        }

        // Check the new shortcut is free before keeping it.
        using (var probe = GlobalHotkey.Register(hotkey, () => { }))
        {
            if (probe is null)
            {
                ShowStatus($"{hotkey} is already used by another app.", DangerBrush);
                return;
            }
        }

        Settings.Hotkey = hotkey;
        ShowStatus($"Saved. {hotkey} shows or hides the overlay.", SuccessBrush);
        StopHotkeyCapture();
        UpdateToggle();
        ScheduleSave();
    }

    private void MoveToPreset(int column, int row)
    {
        EnsureWindow();
        var position = PresetPosition(column, row);
        _window!.Position = position;
        SavePosition(position);
        if (!Settings.Enabled)
        {
            SetEnabled(true);
        }
    }

    // Corners, edges and center of the screen the overlay is on, `ScreenMargin` from the edges.
    private PixelPoint PresetPosition(int column, int row)
    {
        var screen = (_window?.IsVisible == true ? _window.Screens.ScreenFromWindow(_window) : null)
            ?? _owner.Screens.Primary ?? _owner.Screens.All.FirstOrDefault();
        if (screen is null)
        {
            return new PixelPoint(ScreenMargin, ScreenMargin);
        }

        var area = screen.WorkingArea;
        var width = (int)(Settings.Width * screen.Scaling);
        var height = (int)(Settings.Height * screen.Scaling);
        int Place(int start, int length, int size, int index) => index switch
        {
            0 => start + ScreenMargin,
            1 => start + (length - size) / 2,
            _ => start + length - size - ScreenMargin
        };
        return new PixelPoint(Place(area.X, area.Width, width, column), Place(area.Y, area.Height, height, row));
    }

    private void SavePosition(PixelPoint position)
    {
        Settings.X = position.X;
        Settings.Y = position.Y;
        ScheduleSave();
    }

    private void ScheduleSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void ShowStatus(string text, IBrush brush)
    {
        _statusText.Text = text;
        _statusText.Foreground = brush;
        _statusText.IsVisible = text.Length > 0;
    }

    // A row of checkboxes, checked = shown on the overlay (NaN width: as wide as the label).
    private Control ShownItems(IEnumerable<(string Key, object Content, string Label)> items, double itemWidth)
    {
        var panel = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var (key, content, label) in items)
        {
            var checkBox = new CheckBox { Content = content, MinWidth = 0, Width = itemWidth, Margin = new Thickness(0, 0, double.IsNaN(itemWidth) ? 12 : 4, 0) };
            ToolTip.SetTip(checkBox, $"Show {label.ToLowerInvariant()} on the overlay");
            _shownCheckBoxes[key] = checkBox;
            panel.Children.Add(checkBox);
        }

        return panel;
    }

    private void SetShown(string key, bool shown)
    {
        if (shown)
        {
            Settings.Hidden.Remove(key);
        }
        else if (!Settings.Hidden.Contains(key))
        {
            Settings.Hidden.Add(key);
        }

        _window?.SetHidden(Settings.Hidden);
        ScheduleSave();
    }

    private static string PresetName(int column, int row) => (column, row) == (1, 1)
        ? "Center"
        : $"{new[] { "Top", "Middle", "Bottom" }[row]} {new[] { "left", "center", "right" }[column]}";

    private static PathIcon Icon(string data) => new() { Data = Geometry.Parse(data), Width = 14, Height = 14 };

    private static Slider PercentSlider(double minimum) => new()
    {
        Minimum = minimum,
        Maximum = 100,
        SmallChange = 5,
        LargeChange = 10,
        TickFrequency = 5,
        IsSnapToTickEnabled = true,
        Margin = new Thickness(0, -8)
    };

    private static TextBlock ValueText() => new()
    {
        Width = 40,
        TextAlignment = TextAlignment.Right,
        Foreground = TextBrush,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static Control Row(string label, Control content)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("90,*") };
        var text = new TextBlock
        {
            Text = label,
            Foreground = TextBrush,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = content is StackPanel ? VerticalAlignment.Top : VerticalAlignment.Center
        };
        Grid.SetColumn(content, 1);
        grid.Children.Add(text);
        grid.Children.Add(content);
        return grid;
    }

    private static T Docked<T>(T control, Dock dock)
        where T : Control
    {
        DockPanel.SetDock(control, dock);
        return control;
    }
}
