using System.Runtime.InteropServices;
using AlbionPortaler.Client.Models;
using AlbionPortaler.Client.Services.Tooltips;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using static AlbionPortaler.Client.UI.Palette;

namespace AlbionPortaler.Client.UI;

// The "Maps you can reach" graph in a borderless, always-on-top window over the game.
// Mouse clicks go through it to Albion and it never takes the focus, except in edit
// mode, where it can be dragged and resized. By default it is left out of screen
// captures, so screenshots and the minimap and tooltip readers see the game without it.
// Shown in captures (for streams and videos), it is painted out of the readers' captures.
public sealed class OverlayWindow : Window
{
    private const int GwlExStyle = -20;
    private const long WsExTransparent = 0x20;
    private const long WsExToolWindow = 0x80;
    private const long WsExLayered = 0x80000;
    private const long WsExNoActivate = 0x8000000;
    private const uint WdaNone = 0x0;
    private const uint WdaExcludeFromCapture = 0x11;

    private readonly ZoneGraphView _graph = new();
    private readonly Border _frame = new() { CornerRadius = new CornerRadius(10), Padding = new Thickness(10) };
    private readonly Border _editBar;
    private readonly Control _resizeGrip;
    private Point? _resizeOffset;
    private bool _editing;
    private bool _visibleInCaptures;

    public OverlayWindow()
    {
        Title = "Albion Portaler overlay";
        SystemDecorations = SystemDecorations.None;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        CanResize = false;
        Background = Brushes.Transparent;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };

        var doneButton = new Button { Content = "Done", Padding = new Thickness(10, 3), FontSize = 12 };
        doneButton.Classes.Add("primary");
        doneButton.Click += (_, _) => EditingFinished?.Invoke(this, EventArgs.Empty);
        _editBar = new Border
        {
            Background = HeaderBrush,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 4, 4, 4),
            VerticalAlignment = VerticalAlignment.Top,
            IsVisible = false,
            Child = new DockPanel
            {
                Children =
                {
                    Dock(doneButton, Avalonia.Controls.Dock.Right),
                    new TextBlock
                    {
                        Text = "Drag to move · corner to resize",
                        Foreground = TextBrush,
                        FontSize = 12,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 8, 0)
                    }
                }
            }
        };

        _resizeGrip = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M 16,0 L 16,16 L 0,16 Z"),
            Fill = PrimaryBrush,
            Width = 16,
            Height = 16,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, -6, -6),
            Cursor = new Cursor(StandardCursorType.BottomRightCorner),
            IsVisible = false
        };
        _resizeGrip.PointerPressed += (_, e) =>
        {
            e.Pointer.Capture(_resizeGrip);
            var position = e.GetPosition(this);
            _resizeOffset = new Point(Width - position.X, Height - position.Y);
            e.Handled = true;
        };
        _resizeGrip.PointerMoved += (_, e) =>
        {
            if (_resizeOffset is { } offset)
            {
                var position = e.GetPosition(this);
                Width = Math.Max(OverlaySettings.MinSize, position.X + offset.X);
                Height = Math.Max(OverlaySettings.MinSize, position.Y + offset.Y);
            }
        };
        _resizeGrip.PointerReleased += (_, _) =>
        {
            _resizeOffset = null;
            ResizedByUser?.Invoke(this, EventArgs.Empty);
        };

        _frame.Child = new Panel { Children = { _graph, _editBar, _resizeGrip } };
        _frame.PointerPressed += (_, e) =>
        {
            if (_editing && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                BeginMoveDrag(e);
            }
        };
        Content = _frame;

        Opened += (_, _) => ApplyWindowStyles();
        Closed += (_, _) => ScreenCapture.SetPaintedOutWindow(IntPtr.Zero);
    }

    public event EventHandler? EditingFinished;

    // The user resized the window with the grip (moves raise PositionChanged).
    public event EventHandler? ResizedByUser;

    public void SetModel(GraphModel? model) => _graph.SetModel(model);

    // What the graph leaves out; text, dots and icons grow with the window.
    public void SetHidden(IEnumerable<string> hidden) =>
        _graph.Options = new GraphOptions(hidden.ToHashSet(), ScaleWithSize: true, ShowRouteSummary: true);

    public void ApplyLook(double opacity, double backgroundOpacity)
    {
        var surface = ((ISolidColorBrush)BackgroundBrush).Color;
        _frame.Background = new SolidColorBrush(Color.FromArgb((byte)Math.Round(backgroundOpacity * 255), surface.R, surface.G, surface.B));
        _frame.Opacity = opacity;
    }

    public void SetEditing(bool editing)
    {
        _editing = editing;
        _editBar.IsVisible = editing;
        _resizeGrip.IsVisible = editing;
        _frame.BorderBrush = editing ? PrimaryBrush : null;
        _frame.BorderThickness = new Thickness(editing ? 2 : 0);
        ApplyWindowStyles();
    }

    // OverlaySettings.VisibleInCaptures.
    public void SetVisibleInCaptures(bool visible)
    {
        _visibleInCaptures = visible;
        ApplyWindowStyles();
    }

    private void ApplyWindowStyles()
    {
        if (!OperatingSystem.IsWindows() || TryGetPlatformHandle()?.Handle is not { } handle || handle == IntPtr.Zero)
        {
            return;
        }

        var style = GetWindowLongPtr(handle, GwlExStyle).ToInt64() | WsExToolWindow | WsExNoActivate;
        style = _editing ? style & ~(WsExTransparent | WsExLayered) : style | WsExTransparent | WsExLayered;
        SetWindowLongPtr(handle, GwlExStyle, new IntPtr(style));
        SetWindowDisplayAffinity(handle, _visibleInCaptures ? WdaNone : WdaExcludeFromCapture);
        ScreenCapture.SetPaintedOutWindow(_visibleInCaptures ? handle : IntPtr.Zero);
    }

    private static T Dock<T>(T control, Dock dock)
        where T : Control
    {
        DockPanel.SetDock(control, dock);
        return control;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);

    [DllImport("user32.dll")]
    private static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);
}
