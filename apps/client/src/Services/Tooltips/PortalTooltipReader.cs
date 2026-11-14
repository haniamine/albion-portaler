using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Security.Cryptography;

namespace AlbionPortaler.Client.Services.Tooltips;

public sealed record PortalTooltip(string DestinationZoneId, int? Size, int? SlotsLeft, TimeSpan? ClosesIn);

// The orange slots bar of a portal tooltip: filled part = free slots.
public sealed record SlotBar(int Left, int Top, int Width, int Height, int FilledWidth);

// Reads Roads portal tooltips from a screen capture with the OCR built into Windows.
// The slots bar is found by its colors first, so the OCR only runs when a portal
// tooltip is likely on screen.
public sealed class PortalTooltipReader
{
    private const int GapTolerance = 6;
    private const int MinBarWidth = 40;

    private readonly OcrEngine _engine;
    private readonly ZoneCatalog _zones;

    private PortalTooltipReader(OcrEngine engine, ZoneCatalog zones)
    {
        _engine = engine;
        _zones = zones;
    }

    // Null when Windows has no OCR language installed.
    public static PortalTooltipReader? TryCreate(ZoneCatalog zones)
    {
        var english = new Language("en-US");
        var engine = OcrEngine.IsLanguageSupported(english)
            ? OcrEngine.TryCreateFromLanguage(english)
            : OcrEngine.TryCreateFromUserProfileLanguages();
        return engine is null ? null : new PortalTooltipReader(engine, zones);
    }

    public async Task<PortalTooltip?> ReadAsync(ScreenImage image, string currentZoneId)
    {
        // Tooltips open next to the mouse, at the center of the capture.
        var bars = FindSlotBars(image)
            .OrderBy(bar => Math.Abs(bar.Left + bar.Width / 2 - image.Width / 2) + Math.Abs(bar.Top - image.Height / 2))
            .Take(2);

        foreach (var bar in bars)
        {
            if (await ReadTooltipAsync(image, bar, currentZoneId) is { } tooltip)
            {
                return tooltip;
            }
        }

        return null;
    }

    public static IReadOnlyList<SlotBar> FindSlotBars(ScreenImage image)
    {
        var open = new List<(int Left, int Right, int Top, int Bottom, List<int> Filled)>();
        var bars = new List<SlotBar>();

        for (var y = 0; y < image.Height; y++)
        {
            var rowRuns = FindRowRuns(image, y);
            var stillOpen = new List<(int Left, int Right, int Top, int Bottom, List<int> Filled)>();

            foreach (var (left, right, filled) in rowRuns)
            {
                var index = open.FindIndex(group => Math.Abs(group.Left - left) <= 2 && Math.Abs(group.Right - right) <= 2);
                if (index >= 0)
                {
                    var group = open[index];
                    open.RemoveAt(index);
                    group.Filled.Add(filled);
                    stillOpen.Add((group.Left, group.Right, group.Top, y, group.Filled));
                }
                else
                {
                    stillOpen.Add((left, right, y, y, new List<int> { filled }));
                }
            }

            // A row where the text breaks the run does not end the bar.
            stillOpen.AddRange(open.Where(group => y - group.Bottom <= 2));
            bars.AddRange(open.Where(group => y - group.Bottom > 2).Select(ToBar).OfType<SlotBar>());
            open = stillOpen;
        }

        bars.AddRange(open.Select(ToBar).OfType<SlotBar>());

        // The slot refill box ("+ 04:45") has the same dull orange and sits just right of the bar.
        return bars
            .Where(box => !bars.Any(bar =>
                bar != box &&
                bar.Left + bar.Width <= box.Left &&
                box.Left - (bar.Left + bar.Width) <= bar.Width / 5 &&
                Math.Abs(bar.Top - box.Top) <= bar.Height))
            .ToList();

        static SlotBar? ToBar((int Left, int Right, int Top, int Bottom, List<int> Filled) group)
        {
            var width = group.Right - group.Left + 1;
            var height = group.Bottom - group.Top + 1;
            if (height < 4 || height > 40 || width < height * 5)
            {
                return null;
            }

            var filled = group.Filled.Order().ElementAt(group.Filled.Count / 2);
            return new SlotBar(group.Left, group.Top, width, height, filled);
        }
    }

    // Runs of bar colors (bright = free slots, dull = used), allowing gaps for the text
    // drawn over the bar. Returns each run's extent and the width of its bright part.
    private static List<(int Left, int Right, int Filled)> FindRowRuns(ScreenImage image, int y)
    {
        var runs = new List<(int Left, int Right, int Filled)>();
        int? start = null;
        var lastBar = -1;
        var lastBright = -1;

        for (var x = 0; x <= image.Width; x++)
        {
            var kind = x < image.Width ? BarColor(image.Pixel(x, y)) : 0;
            if (kind > 0)
            {
                start ??= x;
                lastBar = x;
                if (kind == 2)
                {
                    lastBright = x;
                }
            }
            else if (start is { } runStart && x - lastBar > GapTolerance)
            {
                if (lastBar - runStart + 1 >= MinBarWidth)
                {
                    runs.Add((runStart, lastBar, lastBright >= runStart ? lastBright - runStart + 1 : 0));
                }

                start = null;
            }
        }

        return runs;
    }

    // 2 = bright orange (free slot), 1 = dull orange (used slot), 0 = anything else.
    private static int BarColor((byte R, byte G, byte B) pixel)
    {
        var (r, g, b) = pixel;
        if (r >= 225 && g is >= 145 and <= 205 && b <= 70)
        {
            return 2;
        }

        return r is >= 120 and <= 170 && g is >= 90 and <= 130 && b is >= 20 and <= 75 && r - b >= 60 ? 1 : 0;
    }

    private async Task<PortalTooltip?> ReadTooltipAsync(ScreenImage image, SlotBar bar, string currentZoneId)
    {
        // The tooltip around its bar: title above, timers below, the slot refill box on the right.
        var width = bar.Width;
        var tooltip = image.Crop(
            bar.Left - width / 10,
            bar.Top - width * 3 / 10,
            width * 17 / 10,
            bar.Height + width * 55 / 100);
        var scale = ScaleFor(tooltip.Width, 3);
        var big = tooltip.Scale(scale);

        var colorLines = await RecognizeAsync(big, padding: 0);
        var lightLines = await RecognizeAsync(big.Mask((r, g, b) => Math.Min(r, Math.Min(g, b)) > 150).Pad(20), padding: 20);

        var destination = PortalTooltipParser.FindDestination(colorLines.Concat(lightLines), _zones, currentZoneId);
        if (destination is null)
        {
            return null;
        }

        var closesIn = PortalTooltipParser.FindClosesIn(lightLines, colorLines) ?? PortalTooltipParser.FindClosesIn(colorLines, colorLines);
        var slots = await ReadSlotsAsync(image, bar);
        return new PortalTooltip(destination, slots?.Size, slots?.SlotsLeft, closesIn);
    }

    // "6/7" is dark text on the orange bar; it is read on its own, much enlarged.
    private async Task<(int SlotsLeft, int Size)?> ReadSlotsAsync(ScreenImage image, SlotBar bar)
    {
        var crop = TextBlock(image.Crop(bar.Left, bar.Top + 1, bar.Width, bar.Height - 2));
        var scale = ScaleFor(crop.Width, Math.Clamp(60 / bar.Height, 3, 8));
        var text = crop.Scale(scale).Mask(IsSlotText).Pad(40);
        var lines = await RecognizeAsync(text, padding: 40);
        var slots = PortalTooltipParser.ParseSlots(string.Join(' ', lines.Select(line => line.Text)));

        // The bright part of the bar shows the same ratio; a reading far from it is an OCR error.
        if (slots is { } value && bar.FilledWidth > 0 &&
            Math.Abs((double)value.SlotsLeft / value.Size - (double)bar.FilledWidth / bar.Width) > 0.25)
        {
            return null;
        }

        return slots;
    }

    // The text centered in the bar (icon + "6/7"), without the bar's edges and fill border.
    private static ScreenImage TextBlock(ScreenImage bar)
    {
        var inkColumns = Enumerable.Range(0, bar.Width)
            .Where(x => Enumerable.Range(0, bar.Height).Any(y =>
            {
                var (r, g, b) = bar.Pixel(x, y);
                return IsSlotText(r, g, b);
            }))
            .ToList();
        if (inkColumns.Count == 0)
        {
            return bar;
        }

        var center = bar.Width / 2;
        var nearest = inkColumns.MinBy(x => Math.Abs(x - center));
        var index = inkColumns.IndexOf(nearest);
        var (first, last) = (index, index);
        while (first > 0 && inkColumns[first] - inkColumns[first - 1] <= bar.Height)
        {
            first--;
        }

        while (last < inkColumns.Count - 1 && inkColumns[last + 1] - inkColumns[last] <= bar.Height)
        {
            last++;
        }

        return bar.Crop(inkColumns[first] - 2, 0, inkColumns[last] - inkColumns[first] + 5, bar.Height);
    }

    // Dark brown text, but not the dull orange of used slots.
    private static bool IsSlotText(byte r, byte g, byte b)
    {
        var luminance = 0.3 * r + 0.59 * g + 0.11 * b;
        var dull = Math.Abs(r - 144) <= 16 && Math.Abs(g - 110) <= 16 && Math.Abs(b - 46) <= 20;
        return luminance < 150 && r - b > 40 && !dull;
    }

    private int ScaleFor(int width, int wanted)
    {
        return Math.Max(1, Math.Min(wanted, (int)(OcrEngine.MaxImageDimension - 100) / Math.Max(1, width)));
    }

    private async Task<IReadOnlyList<OcrLine>> RecognizeAsync(ScreenImage image, int padding)
    {
        if (image.Width == 0 || image.Height == 0)
        {
            return Array.Empty<OcrLine>();
        }

        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(
            CryptographicBuffer.CreateFromByteArray(image.Pixels),
            BitmapPixelFormat.Bgra8,
            image.Width,
            image.Height,
            BitmapAlphaMode.Ignore);
        var result = await _engine.RecognizeAsync(bitmap);

        return result.Lines
            .Where(line => line.Words.Count > 0)
            .Select(line =>
            {
                var left = line.Words.Min(word => word.BoundingRect.X);
                var top = line.Words.Min(word => word.BoundingRect.Y);
                var right = line.Words.Max(word => word.BoundingRect.X + word.BoundingRect.Width);
                var bottom = line.Words.Max(word => word.BoundingRect.Y + word.BoundingRect.Height);
                return new OcrLine(line.Text, left - padding, top - padding, right - left, bottom - top);
            })
            .ToList();
    }
}
