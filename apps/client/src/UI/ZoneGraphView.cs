using System.Globalization;
using AlbionPortaler.Client.Models;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace AlbionPortaler.Client.UI;

// Parts of a map's detail line. Type and Note are always shown; GraphOptions can hide
// the others (by their enum name).
public enum GraphDetailKind
{
    Type,
    Tier,
    Quality,
    Slots,
    TimeLeft,
    Note
}

public sealed record GraphDetail(GraphDetailKind Kind, string Text);

// A highlight on a neighbor: the map the player walked in from (gold), the map the
// graph was centered on before (lavender, when looking around) or, when looking
// around, the player's own map (teal, like the center when it is the player's map).
public enum GraphMark
{
    None,
    CameFrom,
    BrowsedFrom,
    Here
}

// ZoneId: clicking the map centers the graph on it; null for "????" (not clickable).
// KnownPortals: the "(N)" after the name, with GraphOptions.ShowPortalCounts.
// OnRoute: the next jump of the route to the objective (its line glows, with an arrow).
public sealed record GraphNeighbor(
    string Name,
    IReadOnlyList<GraphDetail> Details,
    IBrush Fill,
    IBrush Border,
    IBrush LineBrush,
    double LineWidth,
    bool DashedLine,
    IBrush DetailBrush,
    string? ZoneId,
    MapContents? Contents,
    GraphMark Mark = GraphMark.None,
    int? KnownPortals = null,
    bool OnRoute = false);

// CenterIsHere: the center is the player's map (false while looking around).
// RouteSummary: one line about the route to the objective, with GraphOptions.ShowRouteSummary.
public sealed record GraphModel(
    string CenterName,
    IReadOnlyList<GraphDetail> CenterDetails,
    IBrush CenterFill,
    IBrush CenterBorder,
    MapContents? CenterContents,
    IReadOnlyList<GraphNeighbor> Neighbors,
    int? CenterKnownPortals = null,
    bool CenterIsHere = true,
    string? RouteSummary = null);

// What the graph shows. Hidden holds GraphDetailKind names, MapContentsStrip icon
// names and ZoneGraphView.RouteKey; ScaleWithSize grows text, dots and icons with the
// control (the overlay); ShowPortalCounts adds each map's known portal count after
// its name; ShowRouteSummary writes the route's summary above the graph.
public sealed record GraphOptions(
    IReadOnlySet<string> Hidden,
    bool ScaleWithSize,
    bool ShowPortalCounts = false,
    bool ShowRouteSummary = false)
{
    public static readonly GraphOptions Default = new(new HashSet<string>(), false);
}

// Radial graph: the current map in the middle, the maps you can reach around it.
public sealed class ZoneGraphView : Control
{
    private static readonly Typeface RegularFace = new(FontFamily.Default);
    private static readonly Typeface StrongFace = new(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);
    private static readonly IBrush GlowBrush = Brush.Parse("#332DD4BF");
    private static readonly IBrush RingBrush = Brush.Parse("#1E2B40");

    // The center while looking around another map: neutral, the teal glow means "you".
    private static readonly IBrush BrowseGlowBrush = Brush.Parse("#1FE5EDF6");

    // Mark halos, from the outer ring in, then the ring around the dot.
    public static readonly IBrush CameFromBrush = Brush.Parse("#FDE68A");
    private static readonly IBrush[] CameFromHalo = { Brush.Parse("#14FBBF24"), Brush.Parse("#24FBBF24"), Brush.Parse("#3CFBBF24") };
    public static readonly IBrush BrowsedFromBrush = Brush.Parse("#C4B5FD");
    private static readonly IBrush[] BrowsedFromHalo = { Brush.Parse("#14A78BFA"), Brush.Parse("#24A78BFA") };
    public static readonly IBrush HereBrush = Palette.PrimaryBrush;
    private static readonly IBrush[] HereHalo = { Brush.Parse("#1A2DD4BF"), Brush.Parse("#332DD4BF") };
    private static readonly Cursor HandCursor = new(StandardCursorType.Hand);

    // In GraphOptions.Hidden: the route (next jump and summary) is not drawn.
    public const string RouteKey = "Route";

    // The next jump of the route: white, which no portal size or mark uses.
    public static readonly IBrush RouteBrush = Brushes.White;
    private static readonly IBrush RouteGlowBrush = Brush.Parse("#48FFFFFF");

    // Behind each label, so lines and (on the overlay) the game never cross the text.
    private static readonly IBrush PlateBrush = Brush.Parse("#C0101B2C");
    private static readonly double[] RingDash = { 2.0, 5.0 };
    private static readonly double[] EstimatedDash = { 4.0, 3.0 };

    // Sizes at scale 1; with ScaleWithSize, scale 1 is a 400 px square.
    private const double ScaleBase = 400;
    private const double DotRadius = 8;
    private const double CenterRadius = 13;
    private const double GlowRadius = 26;
    private const double LabelGap = 6;
    private const double EdgeMargin = 4;

    // Contents icons under a label (MapContentsStrip.Entries), 48x34 art scaled down.
    private const double IconWidth = 24;
    private const double IconHeight = 17;
    private const double IconSpacing = 7;

    private readonly List<(Point Center, Rect Label, string ZoneId)> _hitTargets = new();
    private bool _handCursor;
    private GraphModel? _model;
    private GraphOptions _options = GraphOptions.Default;
    private double _hitRadius = 16;

    // The graph starts this far down when a route summary is written above it.
    private double _graphTop;

    public ZoneGraphView()
    {
        ClipToBounds = true;
    }

    // A map's dot or label was clicked (its zone id).
    public event EventHandler<string>? MapClicked;

    // The mouse's back / forward side buttons.
    public event EventHandler? BackRequested;
    public event EventHandler? ForwardRequested;

    public GraphOptions Options
    {
        get => _options;
        set
        {
            _options = value;
            InvalidateVisual();
        }
    }

    public void SetModel(GraphModel? model)
    {
        _model = model;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(Brushes.Transparent, bounds);
        _hitTargets.Clear();

        var scale = _options.ScaleWithSize ? Math.Clamp(Math.Min(bounds.Width, bounds.Height) / ScaleBase, 0.7, 3) : 1;
        if (_model is null)
        {
            var hint = Text("Change map in Albion to see where you are.", 13 * scale, Palette.MutedBrush, RegularFace);
            context.DrawText(hint, new Point(Math.Max(0, (bounds.Width - hint.Width) / 2), (bounds.Height - hint.Height) / 2));
            return;
        }

        // The route summary takes a line at the top; the graph is drawn under it.
        var showRoute = !_options.Hidden.Contains(RouteKey);
        _graphTop = 0;
        if (showRoute && _options.ShowRouteSummary && _model.RouteSummary is { Length: > 0 } summary)
        {
            var text = Text(summary, 13 * scale, Palette.TextBrush, StrongFace);
            text.MaxTextWidth = Math.Max(1, bounds.Width - 20 * scale);
            text.MaxLineCount = 1;
            text.Trimming = TextTrimming.CharacterEllipsis;
            var plate = new Rect((bounds.Width - text.Width) / 2, 3 * scale, text.Width, text.Height);
            context.DrawRectangle(PlateBrush, new Pen(RouteBrush, scale), plate.Inflate(new Thickness(7 * scale, 2 * scale)), 4 * scale, 4 * scale);
            context.DrawText(text, plate.TopLeft);
            _graphTop = text.Height + 10 * scale;
        }

        bounds = new Rect(0, 0, bounds.Width, Math.Max(1, bounds.Height - _graphTop));
        using var shifted = context.PushTransform(Matrix.CreateTranslation(0, _graphTop));

        // Crowded maps are drawn smaller until no label overlaps another or a dot.
        var layout = Arrange(_model, bounds, scale);
        while (layout.Overlaps && layout.Scale > 0.6 * scale)
        {
            layout = Arrange(_model, bounds, layout.Scale * 0.9);
        }

        scale = layout.Scale;
        _hitRadius = 16 * scale;
        var center = bounds.Center;
        var neighbors = _model.Neighbors;
        DrawRing(context, center, layout.Radii);
        for (var index = 0; index < neighbors.Count; index++)
        {
            var neighbor = neighbors[index];
            var pen = new Pen(neighbor.LineBrush, neighbor.LineWidth * scale, neighbor.DashedLine ? new DashStyle(EstimatedDash, 0) : null);
            if (showRoute && neighbor.OnRoute)
            {
                context.DrawLine(new Pen(RouteGlowBrush, (neighbor.LineWidth + 8) * scale, lineCap: PenLineCap.Round), center, layout.Points[index]);
            }

            context.DrawLine(pen, center, layout.Points[index]);
            if (showRoute && neighbor.OnRoute)
            {
                DrawRouteArrow(context, center, layout.Points[index], scale);
            }
        }

        for (var index = 0; index < neighbors.Count; index++)
        {
            DrawMarkHalo(context, neighbors[index].Mark, layout.Points[index], scale);
        }

        for (var index = 0; index < neighbors.Count; index++)
        {
            var neighbor = neighbors[index];
            context.DrawEllipse(neighbor.Fill, new Pen(neighbor.Border, 2 * scale), layout.Points[index], DotRadius * scale, DotRadius * scale);
            var markBrush = MarkBrush(neighbor.Mark) ?? (showRoute && neighbor.OnRoute ? RouteBrush : null);
            DrawLabel(context, layout.Labels[index], layout.Rects[index], layout.Directions[index].X, scale,
                markBrush is null ? null : new Pen(markBrush, (neighbor.Mark == GraphMark.BrowsedFrom ? 1 : 1.5) * scale));
            if (neighbor.ZoneId is not null)
            {
                _hitTargets.Add((layout.Points[index], layout.Rects[index], neighbor.ZoneId));
            }
        }

        context.DrawEllipse(_model.CenterIsHere ? GlowBrush : BrowseGlowBrush, null, center, GlowRadius * scale, GlowRadius * scale);
        context.DrawEllipse(_model.CenterFill, new Pen(_model.CenterBorder, 3 * scale), center, CenterRadius * scale, CenterRadius * scale);
        DrawLabel(context, layout.Labels[^1], layout.Rects[^1], layout.Directions[^1].X, scale);
    }

    // Labels, Rects and Directions hold the neighbors then the current map.
    private sealed record Layout(
        double Scale,
        Thickness Radii,
        IReadOnlyList<Point> Points,
        IReadOnlyList<Label> Labels,
        IReadOnlyList<Rect> Rects,
        IReadOnlyList<Vector> Directions,
        bool Overlaps);

    private Layout Arrange(GraphModel model, Rect bounds, double scale)
    {
        var center = bounds.Center;
        var neighbors = model.Neighbors;
        var directions = neighbors
            .Select((_, index) => Direction(-Math.PI / 2 + index * 2 * Math.PI / Math.Max(1, neighbors.Count)))
            .ToList();
        var labels = neighbors.Select(neighbor => Measure(neighbor.Name, neighbor.KnownPortals, 12, neighbor.Details, neighbor.DetailBrush, neighbor.Contents, scale)).ToList();
        var centerLabel = Measure(model.CenterName, model.CenterKnownPortals, 14, model.CenterDetails, Palette.MutedBrush, model.CenterContents, scale);

        // How far the dots can go on each side (left, right, up, down) with every label,
        // placed outside its dot, still on screen, so the graph fills the whole area;
        // never so close that the current map's label has no room.
        var dotRadius = DotRadius * scale;
        var gap = LabelGap * scale;
        var margin = EdgeMargin * scale;
        double left = bounds.Width / 2 - margin - dotRadius, right = left;
        double up = bounds.Height / 2 - margin - dotRadius, down = up;
        for (var index = 0; index < neighbors.Count; index++)
        {
            var direction = directions[index];
            var size = labels[index].Size;
            var reach = dotRadius + gap + EdgeDistance(direction, size);
            if (Math.Abs(direction.X) > 0.2)
            {
                var limit = (bounds.Width / 2 - margin - size.Width / 2) / Math.Abs(direction.X) - reach;
                if (direction.X < 0) left = Math.Min(left, limit);
                else right = Math.Min(right, limit);
            }

            if (Math.Abs(direction.Y) > 0.2)
            {
                var limit = (bounds.Height / 2 - margin - size.Height / 2) / Math.Abs(direction.Y) - reach;
                if (direction.Y < 0) up = Math.Min(up, limit);
                else down = Math.Min(down, limit);
            }
        }

        var minimumRadius = (GlowRadius + LabelGap + 8) * scale + centerLabel.Size.Height;
        var radii = new Thickness(Math.Max(left, minimumRadius), Math.Max(up, minimumRadius), Math.Max(right, minimumRadius), Math.Max(down, minimumRadius));
        var points = directions
            .Select(direction => new Point(
                center.X + direction.X * (direction.X < 0 ? radii.Left : radii.Right),
                center.Y + direction.Y * (direction.Y < 0 ? radii.Top : radii.Bottom)))
            .ToList();

        // Labels sit outside their dot, in the direction of the line, then are pushed
        // apart where they still overlap each other or a dot.
        var rects = new List<Rect>();
        for (var index = 0; index < neighbors.Count; index++)
        {
            var labelCenter = points[index] + directions[index] * (dotRadius + gap + EdgeDistance(directions[index], labels[index].Size));
            rects.Add(Clamp(CenteredRect(labelCenter, labels[index].Size), bounds, margin));
        }

        var centerDirection = Direction(CenterLabelAngle(directions.Select(direction => Math.Atan2(direction.Y, direction.X)).ToList()));
        var centerReach = GlowRadius * scale + gap + EdgeDistance(centerDirection, centerLabel.Size);
        rects.Add(Clamp(CenteredRect(center + centerDirection * centerReach, centerLabel.Size), bounds, margin));
        var obstacles = points
            .Select(point => CenteredRect(point, new Size(2 * dotRadius, 2 * dotRadius)))
            .Append(CenteredRect(center, new Size(2 * GlowRadius * scale, 2 * GlowRadius * scale)))
            .ToList();
        var overlaps = !Separate(rects, obstacles, bounds, margin, 10 * scale);

        labels.Add(centerLabel);
        directions.Add(centerDirection);
        return new Layout(scale, radii, points, labels, rects, directions, overlaps);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        switch (e.GetCurrentPoint(this).Properties.PointerUpdateKind)
        {
            case PointerUpdateKind.LeftButtonPressed when HitTest(e.GetPosition(this)) is { } zoneId:
                MapClicked?.Invoke(this, zoneId);
                e.Handled = true;
                break;
            case PointerUpdateKind.XButton1Pressed:
                BackRequested?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
                break;
            case PointerUpdateKind.XButton2Pressed:
                ForwardRequested?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
                break;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var clickable = HitTest(e.GetPosition(this)) is not null;
        if (clickable != _handCursor)
        {
            _handCursor = clickable;
            Cursor = clickable ? HandCursor : Cursor.Default;
        }
    }

    // The map whose dot or label is under the pointer.
    private string? HitTest(Point position)
    {
        position = new Point(position.X, position.Y - _graphTop);
        foreach (var (point, label, zoneId) in _hitTargets)
        {
            var dx = point.X - position.X;
            var dy = point.Y - position.Y;
            if (dx * dx + dy * dy <= _hitRadius * _hitRadius || label.Inflate(4).Contains(position))
            {
                return zoneId;
            }
        }

        return null;
    }

    private sealed record Label(
        FormattedText Name,
        FormattedText? Detail,
        IReadOnlyList<(string Icon, int Count, string Label)> Icons,
        Size Size);

    private Label Measure(string name, int? knownPortals, double nameSize, IReadOnlyList<GraphDetail> details, IBrush detailBrush, MapContents? contents, double scale)
    {
        // "Name (3)", the count in the muted color and regular weight.
        var count = _options.ShowPortalCounts && knownPortals is { } known ? $" ({known.ToString(CultureInfo.InvariantCulture)})" : "";
        var nameText = Text(name + count, nameSize * scale, Palette.TextBrush, StrongFace);
        if (count.Length > 0)
        {
            nameText.SetForegroundBrush(Palette.MutedBrush, name.Length, count.Length);
            nameText.SetFontWeight(FontWeight.Normal, name.Length, count.Length);
        }

        var shown = details
            .Where(detail => detail.Kind is GraphDetailKind.Type or GraphDetailKind.Note || !_options.Hidden.Contains(detail.Kind.ToString()))
            .Select(detail => detail.Text)
            .ToList();
        var detailText = shown.Count > 0 ? Text(string.Join(" · ", shown), 11 * scale, detailBrush, RegularFace) : null;
        var icons = MapContentsStrip.Entries(contents).Where(entry => !_options.Hidden.Contains(entry.Icon)).ToList();

        var width = Math.Max(nameText.Width, detailText?.Width ?? 0);
        var height = nameText.Height;
        if (detailText is not null)
        {
            height += detailText.Height;
        }

        if (icons.Count > 0)
        {
            width = Math.Max(width, IconsWidth(icons.Count, scale));
            height += (3 + IconHeight) * scale;
        }

        return new Label(nameText, detailText, icons, new Size(width, height));
    }

    // Lines are left-aligned when the label is right of its dot, right-aligned when left
    // of it, centered above or below.
    private void DrawLabel(DrawingContext context, Label label, Rect rect, double directionX, double scale, IPen? plateBorder = null)
    {
        context.DrawRectangle(PlateBrush, plateBorder, rect.Inflate(new Thickness(4 * scale, 1 * scale)), 4 * scale, 4 * scale);
        double X(double width) => directionX > 0.35 ? rect.X : directionX < -0.35 ? rect.Right - width : rect.X + (rect.Width - width) / 2;

        var y = rect.Y;
        context.DrawText(label.Name, new Point(X(label.Name.Width), y));
        y += label.Name.Height;
        if (label.Detail is not null)
        {
            context.DrawText(label.Detail, new Point(X(label.Detail.Width), y));
            y += label.Detail.Height;
        }

        if (label.Icons.Count == 0)
        {
            return;
        }

        y += 3 * scale;
        var x = X(IconsWidth(label.Icons.Count, scale));
        foreach (var (icon, count, _) in label.Icons)
        {
            if (MapContentsStrip.LoadIcon(icon) is { } bitmap)
            {
                context.DrawImage(bitmap, new Rect(x, y, IconWidth * scale, IconHeight * scale));
            }

            if (count > 1)
            {
                var badge = new Point(x + (IconWidth - 2) * scale, y + 2 * scale);
                context.DrawEllipse(MapContentsStrip.BadgeBrush, null, badge, 6 * scale, 6 * scale);
                var number = Text(count.ToString(CultureInfo.InvariantCulture), 9 * scale, Brushes.White, StrongFace);
                context.DrawText(number, new Point(badge.X - number.Width / 2, badge.Y - number.Height / 2));
            }

            x += (IconWidth + IconSpacing) * scale;
        }
    }

    // An arrowhead pointing at the next map of the route, halfway along its line.
    private static void DrawRouteArrow(DrawingContext context, Point center, Point point, double scale)
    {
        var line = point - center;
        var length = Math.Sqrt(line.X * line.X + line.Y * line.Y);
        var free = length - (GlowRadius + DotRadius) * scale;
        if (free < 16 * scale)
        {
            return;
        }

        var direction = line / length;
        var normal = new Vector(-direction.Y, direction.X);
        var tip = center + direction * (GlowRadius * scale + free / 2 + 6 * scale);
        var back = tip - direction * 12 * scale;
        var geometry = new StreamGeometry();
        using (var arrow = geometry.Open())
        {
            arrow.BeginFigure(tip, true);
            arrow.LineTo(back + normal * 6.5 * scale);
            arrow.LineTo(back - normal * 6.5 * scale);
            arrow.EndFigure(true);
        }

        context.DrawGeometry(RouteBrush, new Pen(PlateBrush, scale), geometry);
    }

    private static IBrush? MarkBrush(GraphMark mark) => mark switch
    {
        GraphMark.CameFrom => CameFromBrush,
        GraphMark.BrowsedFrom => BrowsedFromBrush,
        GraphMark.Here => HereBrush,
        _ => null
    };

    // Soft rings fading outwards, then a bright ring hugging the dot. The map you came
    // from in game glows most; the one centered before, while looking around, least.
    private static void DrawMarkHalo(DrawingContext context, GraphMark mark, Point point, double scale)
    {
        if (MarkBrush(mark) is not { } ringBrush)
        {
            return;
        }

        var (halo, radii, ringWidth) = mark switch
        {
            GraphMark.CameFrom => (CameFromHalo, new[] { 2.4, 1.9, 1.5 }, 2.0),
            GraphMark.BrowsedFrom => (BrowsedFromHalo, new[] { 2.0, 1.5 }, 1.5),
            _ => (HereHalo, new[] { 2.3, 1.7 }, 2.0)
        };
        for (var index = 0; index < radii.Length; index++)
        {
            var radius = DotRadius * radii[index] * scale;
            context.DrawEllipse(halo[index], null, point, radius, radius);
        }

        var ring = (DotRadius + 3.5) * scale;
        context.DrawEllipse(null, new Pen(ringBrush, ringWidth * scale), point, ring, ring);
    }

    // An ellipse with its own radius on each side (four quarter arcs).
    private static void DrawRing(DrawingContext context, Point center, Thickness radii)
    {
        var geometry = new StreamGeometry();
        using (var ring = geometry.Open())
        {
            ring.BeginFigure(new Point(center.X + radii.Right, center.Y), false);
            ring.ArcTo(new Point(center.X, center.Y + radii.Bottom), new Size(radii.Right, radii.Bottom), 0, false, SweepDirection.Clockwise);
            ring.ArcTo(new Point(center.X - radii.Left, center.Y), new Size(radii.Left, radii.Bottom), 0, false, SweepDirection.Clockwise);
            ring.ArcTo(new Point(center.X, center.Y - radii.Top), new Size(radii.Left, radii.Top), 0, false, SweepDirection.Clockwise);
            ring.ArcTo(new Point(center.X + radii.Right, center.Y), new Size(radii.Right, radii.Top), 0, false, SweepDirection.Clockwise);
            ring.EndFigure(false);
        }

        context.DrawGeometry(null, new Pen(RingBrush, 1, new DashStyle(RingDash, 0)), geometry);
    }

    private static double IconsWidth(int count, double scale) => (count * IconWidth + (count - 1) * IconSpacing) * scale;

    // Below the current map unless a portal line goes that way: then above, right or left,
    // whichever is furthest from every line.
    private static double CenterLabelAngle(IReadOnlyList<double> angles)
    {
        (double Angle, double Penalty)[] candidates = { (Math.PI / 2, 0), (-Math.PI / 2, 0.05), (0, 0.4), (Math.PI, 0.4) };
        return candidates
            .OrderByDescending(candidate =>
                (angles.Count == 0 ? Math.PI : angles.Min(angle => AngleBetween(angle, candidate.Angle))) - candidate.Penalty)
            .First()
            .Angle;
    }

    private static double AngleBetween(double first, double second)
    {
        var difference = Math.Abs(first - second) % (2 * Math.PI);
        return difference > Math.PI ? 2 * Math.PI - difference : difference;
    }

    private static Vector Direction(double angle) => new(Math.Cos(angle), Math.Sin(angle));

    // Distance from a rectangle's center to its edge along `direction` (a unit vector).
    private static double EdgeDistance(Vector direction, Size size)
    {
        var x = Math.Abs(direction.X) > 1e-6 ? size.Width / 2 / Math.Abs(direction.X) : double.MaxValue;
        var y = Math.Abs(direction.Y) > 1e-6 ? size.Height / 2 / Math.Abs(direction.Y) : double.MaxValue;
        return Math.Min(x, y);
    }

    private static Rect CenteredRect(Point center, Size size) => new(center.X - size.Width / 2, center.Y - size.Height / 2, size.Width, size.Height);

    private static Rect Clamp(Rect rect, Rect bounds, double margin)
    {
        var x = Math.Clamp(rect.X, margin, Math.Max(margin, bounds.Width - rect.Width - margin));
        var y = Math.Clamp(rect.Y, margin, Math.Max(margin, bounds.Height - rect.Height - margin));
        return new Rect(x, y, rect.Width, rect.Height);
    }

    // Moves overlapping labels apart along the shorter overlap (usually vertically), and
    // labels off the fixed obstacles (dots and the current map's label).
    // Returns false when labels still overlap afterwards.
    private static bool Separate(List<Rect> rects, IReadOnlyList<Rect> obstacles, Rect bounds, double margin, double spacing)
    {
        for (var iteration = 0; iteration < 60; iteration++)
        {
            var moved = false;
            for (var index = 0; index < rects.Count; index++)
            {
                for (var other = index + 1; other < rects.Count; other++)
                {
                    if (Push(rects[index], rects[other], spacing) is { } push)
                    {
                        rects[index] = Clamp(rects[index].Translate(push / 2), bounds, margin);
                        rects[other] = Clamp(rects[other].Translate(-push / 2), bounds, margin);
                        moved = true;
                    }
                }

                foreach (var obstacle in obstacles)
                {
                    if (Push(rects[index], obstacle, spacing) is { } push)
                    {
                        rects[index] = Clamp(rects[index].Translate(push), bounds, margin);
                        moved = true;
                    }
                }
            }

            if (!moved)
            {
                return true;
            }
        }

        return !rects.Where((rect, index) =>
                rects.Skip(index + 1).Concat(obstacles).Any(other => Push(rect, other, 0) is not null))
            .Any();
    }

    // How far `first` must move to stop overlapping `second` (with `spacing` between them).
    private static Vector? Push(Rect first, Rect second, double spacing)
    {
        var overlapX = Math.Min(first.Right, second.Right) - Math.Max(first.X, second.X) + spacing;
        var overlapY = Math.Min(first.Bottom, second.Bottom) - Math.Max(first.Y, second.Y) + spacing;
        if (overlapX <= 0 || overlapY <= 0)
        {
            return null;
        }

        return overlapY <= overlapX
            ? new Vector(0, first.Center.Y <= second.Center.Y ? -overlapY : overlapY)
            : new Vector(first.Center.X <= second.Center.X ? -overlapX : overlapX, 0);
    }

    private static FormattedText Text(string text, double size, IBrush brush, Typeface typeface) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, size, brush);
}
