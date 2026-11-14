using AlbionPortaler.Client.Services.Tooltips;

namespace AlbionPortaler.Client.Services.Minimap;

// A portal icon found on the minimap, in pixels of the scanned image.
public sealed record MinimapPortalIcon(int X, int Y, int Pixels);

// Finds Roads portal icons on the minimap (bottom right of the Albion window).
// Every portal icon has a bright cyan center: a blue swirl, or a gold one for the
// portal the player stands next to. Measured at 1080p, a full icon center is ~60-85
// cyan pixels in a ~11x15 box. Other cyan on screen is ruled out by:
//   - dungeon entrances: a cyan doorway in a stone arch with white highlights;
//   - the player arrow: a flat cyan shape (it merges into a portal it stands on);
//   - the sky and water outside the minimap: not surrounded by the dark map.
// A portal half hidden behind a chest still shows a small cyan patch without white.
public static class MinimapPortalDetector
{
    private const double ReferenceHeight = 1080;

    // The part of the window that holds the minimap at any UI scale.
    public const double RegionLeft = 0.75;
    public const double RegionTop = 0.6;

    // scale = window height / 1080.
    public static IReadOnlyList<MinimapPortalIcon> Detect(ScreenImage image, double scale)
    {
        var area = scale * scale;
        var minPixels = Math.Max(4, (int)(8 * area));
        var maxPixels = (int)(400 * area) + 1;
        var radius = Math.Max(4, (int)Math.Round(9 * scale));
        var darkRadius = Math.Max(6, (int)Math.Round(14 * scale));
        var mergeDistance = 10 * scale;

        var icons = new List<MinimapPortalIcon>();
        foreach (var blob in FindCyanBlobs(image))
        {
            if (blob.Pixels < minPixels || blob.Pixels > maxPixels)
            {
                continue;
            }

            // The player arrow alone is about twice as wide as it is tall.
            if (blob.Height < blob.Width * 0.6)
            {
                continue;
            }

            // The icon fills most of the close patch, so the dark ground is measured wider.
            var (dark, _) = Surroundings(image, blob.X, blob.Y, darkRadius);
            var (_, white) = Surroundings(image, blob.X, blob.Y, radius);
            if (dark < (2 * darkRadius + 1) * (2 * darkRadius + 1) * 0.2 || white >= Math.Max(4, 8 * area))
            {
                continue;
            }

            // A swirl's center can split in two around its white streak.
            var near = icons.FindIndex(icon => Math.Abs(icon.X - blob.X) <= mergeDistance && Math.Abs(icon.Y - blob.Y) <= mergeDistance);
            if (near >= 0)
            {
                var other = icons[near];
                icons[near] = other with { Pixels = other.Pixels + blob.Pixels };
                continue;
            }

            icons.Add(new MinimapPortalIcon(blob.X, blob.Y, blob.Pixels));
        }

        return icons;
    }

    private static bool IsCyan(byte r, byte g, byte b)
    {
        return b >= 200 && g >= 150 && r <= 170 && b - r >= 60;
    }

    // Dark minimap ground and white stone highlights around a point.
    private static (int Dark, int White) Surroundings(ScreenImage image, int x, int y, int radius)
    {
        var dark = 0;
        var white = 0;
        for (var row = Math.Max(0, y - radius); row <= Math.Min(image.Height - 1, y + radius); row++)
        {
            for (var column = Math.Max(0, x - radius); column <= Math.Min(image.Width - 1, x + radius); column++)
            {
                var (r, g, b) = image.Pixel(column, row);
                if (r < 90 && g < 70 && b < 100)
                {
                    dark++;
                }
                else if (r >= 200 && g >= 200 && b >= 200)
                {
                    white++;
                }
            }
        }

        return (dark, white);
    }

    private readonly record struct Blob(int X, int Y, int Width, int Height, int Pixels);

    private static List<Blob> FindCyanBlobs(ScreenImage image)
    {
        var width = image.Width;
        var height = image.Height;
        var cyan = new bool[width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var (r, g, b) = image.Pixel(x, y);
                cyan[y * width + x] = IsCyan(r, g, b);
            }
        }

        var blobs = new List<Blob>();
        var stack = new Stack<int>();
        for (var start = 0; start < cyan.Length; start++)
        {
            if (!cyan[start])
            {
                continue;
            }

            cyan[start] = false;
            stack.Push(start);
            int count = 0, sumX = 0, sumY = 0;
            int left = int.MaxValue, right = -1, top = int.MaxValue, bottom = -1;

            while (stack.TryPop(out var index))
            {
                var x = index % width;
                var y = index / width;
                count++;
                sumX += x;
                sumY += y;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);

                for (var dy = -1; dy <= 1; dy++)
                {
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        var nx = x + dx;
                        var ny = y + dy;
                        if (nx >= 0 && nx < width && ny >= 0 && ny < height && cyan[ny * width + nx])
                        {
                            cyan[ny * width + nx] = false;
                            stack.Push(ny * width + nx);
                        }
                    }
                }
            }

            blobs.Add(new Blob(sumX / count, sumY / count, right - left + 1, bottom - top + 1, count));
        }

        return blobs;
    }
}
