using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace AlbionPortaler.Client.UI;

// Colors match apps/web/lib/zone-colors.ts so the client and the web map read the same.
public static class Palette
{
    public static readonly IBrush BackgroundBrush = Brush.Parse("#08111F");
    public static readonly IBrush HeaderBrush = Brush.Parse("#0B1628");
    public static readonly IBrush SurfaceBrush = Brush.Parse("#111D2F");
    public static readonly IBrush SubtleSurfaceBrush = Brush.Parse("#162338");
    public static readonly IBrush HoverBrush = Brush.Parse("#1D2C44");
    public static readonly IBrush PanelBorderBrush = Brush.Parse("#243247");
    public static readonly IBrush PrimaryBrush = Brush.Parse("#2DD4BF");
    public static readonly IBrush PrimaryHoverBrush = Brush.Parse("#5EEAD4");
    public static readonly IBrush OnPrimaryBrush = Brush.Parse("#04111D");
    public static readonly IBrush TextBrush = Brush.Parse("#E5EDF6");
    public static readonly IBrush MutedBrush = Brush.Parse("#94A3B8");
    public static readonly IBrush SuccessBrush = Brush.Parse("#4ADE80");
    public static readonly IBrush WarningBrush = Brush.Parse("#F59E0B");
    public static readonly IBrush DangerBrush = Brush.Parse("#F87171");
    public static readonly IBrush HomeBrush = Brush.Parse("#C084FC");

    private static readonly Dictionary<string, (IBrush Fill, IBrush Border, string Label)> ZoneStyles = new()
    {
        ["road"] = (Brush.Parse("#14B8A6"), Brush.Parse("#5EEAD4"), "Road"),
        ["road-hideout"] = (Brush.Parse("#0D9488"), Brush.Parse("#99F6E4"), "Road (hideout zone)"),
        ["black"] = (Brush.Parse("#1C1A2B"), Brush.Parse("#A1A1AA"), "Black zone"),
        ["red"] = (Brush.Parse("#EF4444"), Brush.Parse("#FCA5A5"), "Red zone"),
        ["yellow"] = (Brush.Parse("#F59E0B"), Brush.Parse("#FCD34D"), "Yellow zone"),
        ["blue"] = (Brush.Parse("#3B82F6"), Brush.Parse("#93C5FD"), "Blue zone"),
        ["city"] = (Brush.Parse("#E2E8F0"), Brush.Parse("#F8FAFC"), "City"),
        ["other"] = (Brush.Parse("#64748B"), Brush.Parse("#94A3B8"), "Instance")
    };

    private static readonly IBrush DeepRoadBrush = Brush.Parse("#0F766E");

    // In-game portal colors: green (2), blue (7), gold (20).
    public static IBrush SizeBrush(int? size) => size switch
    {
        2 => Brush.Parse("#22C55E"),
        7 => Brush.Parse("#38BDF8"),
        20 => Brush.Parse("#FACC15"),
        _ => Brush.Parse("#64748B")
    };

    public static (IBrush Fill, IBrush Border, string Label) ZoneStyle(string? color, bool deep = false)
    {
        var style = ZoneStyles.TryGetValue(color ?? "other", out var found) ? found : ZoneStyles["other"];
        return deep ? (DeepRoadBrush, style.Border, $"Deep {style.Label.ToLowerInvariant()}") : style;
    }

    public static IEnumerable<IStyle> CreateStyles()
    {
        yield return new Style(x => x.OfType<Button>().Class("primary"))
        {
            Setters =
            {
                new Setter(TemplatedControl.BackgroundProperty, PrimaryBrush),
                new Setter(TemplatedControl.ForegroundProperty, OnPrimaryBrush),
                new Setter(TemplatedControl.FontWeightProperty, FontWeight.SemiBold),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(14, 8))
            }
        };
        yield return HoverStyle("primary", PrimaryHoverBrush, OnPrimaryBrush);

        yield return new Style(x => x.OfType<Button>().Class("secondary"))
        {
            Setters =
            {
                new Setter(TemplatedControl.BackgroundProperty, SubtleSurfaceBrush),
                new Setter(TemplatedControl.ForegroundProperty, TextBrush),
                new Setter(TemplatedControl.BorderBrushProperty, PanelBorderBrush),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(1)),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(14, 8))
            }
        };
        yield return HoverStyle("secondary", HoverBrush, Brushes.White);

        yield return new Style(x => x.OfType<Button>().Class("nav"))
        {
            Setters =
            {
                new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent),
                new Setter(TemplatedControl.ForegroundProperty, MutedBrush),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(14, 7)),
                new Setter(TemplatedControl.FontWeightProperty, FontWeight.SemiBold)
            }
        };
        yield return new Style(x => x.OfType<Button>().Class("nav").Class("active"))
        {
            Setters =
            {
                new Setter(TemplatedControl.BackgroundProperty, Brush.Parse("#12343A")),
                new Setter(TemplatedControl.ForegroundProperty, TextBrush)
            }
        };
        yield return HoverStyle("nav", SubtleSurfaceBrush, Brushes.White);
        yield return HoverStyle("close", Brush.Parse("#C42B1C"), Brushes.White);

        // Sidebar navigation: full-width rows with an icon; the active page is tinted teal.
        yield return new Style(x => x.OfType<Button>().Class("side"))
        {
            Setters =
            {
                new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent),
                new Setter(TemplatedControl.ForegroundProperty, MutedBrush),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(12, 9)),
                new Setter(TemplatedControl.FontWeightProperty, FontWeight.SemiBold),
                new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(6)),
                new Setter(Layoutable.HorizontalAlignmentProperty, HorizontalAlignment.Stretch),
                new Setter(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch)
            }
        };
        yield return new Style(x => x.OfType<Button>().Class("side").Class("active"))
        {
            Setters =
            {
                new Setter(TemplatedControl.BackgroundProperty, Brush.Parse("#12343A")),
                new Setter(TemplatedControl.ForegroundProperty, TextBrush)
            }
        };
        yield return new Style(x => x.OfType<Button>().Class("side").Class("active").Descendant().OfType<PathIcon>())
        {
            Setters = { new Setter(TemplatedControl.ForegroundProperty, PrimaryBrush) }
        };
        yield return HoverStyle("side", SubtleSurfaceBrush, Brushes.White);

        yield return new Style(x => x.OfType<Button>().Class("row"))
        {
            Setters =
            {
                new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(8, 6)),
                new Setter(Layoutable.HorizontalAlignmentProperty, HorizontalAlignment.Stretch),
                new Setter(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch)
            }
        };
        yield return HoverStyle("row", SubtleSurfaceBrush, TextBrush);

        yield return new Style(x => x.OfType<FlyoutPresenter>())
        {
            Setters =
            {
                new Setter(TemplatedControl.BackgroundProperty, SurfaceBrush),
                new Setter(TemplatedControl.BorderBrushProperty, PanelBorderBrush),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(16))
            }
        };
    }

    private static Style HoverStyle(string className, IBrush background, IBrush foreground)
    {
        return new Style(x => x.OfType<Button>()
            .Class(className)
            .Class(":pointerover")
            .Template()
            .OfType<ContentPresenter>()
            .Name("PART_ContentPresenter"))
        {
            Setters =
            {
                new Setter(ContentPresenter.BackgroundProperty, background),
                new Setter(ContentPresenter.ForegroundProperty, foreground)
            }
        };
    }
}
