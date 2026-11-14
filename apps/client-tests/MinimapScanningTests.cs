using AlbionPortaler.Client.Models;
using AlbionPortaler.Client.Services;
using AlbionPortaler.Client.Services.Minimap;
using AlbionPortaler.Client.Services.Tooltips;
using Windows.Graphics.Imaging;
using Windows.Security.Cryptography;
using Windows.Storage;
using Xunit;

namespace AlbionPortaler.Client.Tests;

// Fixtures are the bottom-right part of a 1920x1080 Albion window (x >= 75%, y >= 60%).
public sealed class MinimapScanningTests
{
    private static async Task<ScreenImage> LoadFixtureAsync(string name)
    {
        var file = await StorageFile.GetFileFromPathAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
        using var stream = await file.OpenReadAsync();
        var decoder = await BitmapDecoder.CreateAsync(stream);
        using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore);
        var buffer = new Windows.Storage.Streams.Buffer((uint)(bitmap.PixelWidth * bitmap.PixelHeight * 4));
        bitmap.CopyToBuffer(buffer);
        CryptographicBuffer.CopyToByteArray(buffer, out var pixels);
        return new ScreenImage(bitmap.PixelWidth, bitmap.PixelHeight, pixels);
    }

    [Fact]
    public async Task FindsEveryPortalButNotDungeonsOrThePlayerArrow()
    {
        // Silos-Oyarlum: 3 blue portals and a gold one (4 known portals), 2 group
        // dungeons with the same cyan doorway, and the player arrow next to the gold portal.
        var image = await LoadFixtureAsync("minimap-silos-oyarlum.png");

        var icons = MinimapPortalDetector.Detect(image, 1);

        Assert.Equal(4, icons.Count);
    }

    [Fact]
    public async Task CountsAPortalHalfHiddenBehindAChest()
    {
        // Suyitos-Ofugtum: the gold portal under the player arrow, 2 blue portals, one
        // mostly covered by a green chest, and a dungeon entrance.
        var image = await LoadFixtureAsync("minimap-suyitos-ofugtum.png");

        var icons = MinimapPortalDetector.Detect(image, 1);

        Assert.Equal(4, icons.Count);
    }

    [Fact]
    public void ScannerReportsOneCountPerVisitOnceItHolds()
    {
        using var log = new LogService();
        var tracker = new MapTracker();
        using var scanner = new MinimapScanner(new SettingsService(log), TestData.Zones, tracker, log);
        var start = DateTime.UtcNow;
        tracker.Apply(new MapPacketSignal(MapSignalKind.WalkedThrough, "TNL-135", null, start));
        MinimapScan? Read(int count, int second) => scanner.Observe("TNL-135", count, start.AddSeconds(second));

        // Still loading, then three equal readings.
        Assert.Null(Read(4, 1));
        Assert.Null(Read(4, 4));
        Assert.Null(Read(4, 6));
        Assert.Equal(new MinimapScan("TNL-135", 4, start.AddSeconds(8)), Read(4, 8));
        Assert.Null(Read(4, 10));

        // Later readings drift as the player moves (icons scroll out, other cyan marks come
        // in): none is reported, so a portal already identified never comes back as "????".
        Assert.Null(Read(3, 12));
        Assert.Null(Read(3, 14));
        Assert.Null(Read(3, 16));
        Assert.Null(Read(0, 18));
        Assert.Null(Read(0, 20));
        Assert.Null(Read(0, 22));

        for (var second = 24; second <= 60; second += 2)
        {
            Assert.Null(Read(5, second));
        }

        // The next visit gets its own count.
        tracker.Apply(new MapPacketSignal(MapSignalKind.WalkedThrough, "TNL-073", null, start.AddSeconds(70)));
        Assert.Null(scanner.Observe("TNL-073", 2, start.AddSeconds(74)));
        Assert.Null(scanner.Observe("TNL-073", 2, start.AddSeconds(76)));
        Assert.Equal(2, scanner.Observe("TNL-073", 2, start.AddSeconds(78))?.PortalCount);
    }

    [Fact]
    public async Task OverlayShownInCapturesIsPaintedOutBeforeCounting()
    {
        // The overlay's dark background with a light blue dot of its graph (#38BDF8, the
        // 7-slot portal color) passes for a portal icon. Shown in captures, the overlay's
        // window is painted black in the reader's capture (ScreenCapture), which removes it.
        var image = await LoadFixtureAsync("minimap-silos-oyarlum.png");
        const int left = 20, top = 20, size = 40;
        for (var y = top; y < top + size; y++)
        {
            for (var x = left; x < left + size; x++)
            {
                var dot = Math.Abs(x - left - size / 2) <= 4 && Math.Abs(y - top - size / 2) <= 5;
                var index = (y * image.Width + x) * 4;
                (image.Pixels[index + 2], image.Pixels[index + 1], image.Pixels[index]) = dot ? ((byte)0x38, (byte)0xBD, (byte)0xF8) : ((byte)0x08, (byte)0x11, (byte)0x1F);
            }
        }

        Assert.Equal(5, MinimapPortalDetector.Detect(image, 1).Count);

        image.Clear(left, top, size, size);

        Assert.Equal(4, MinimapPortalDetector.Detect(image, 1).Count);
    }

    [Fact]
    public void ClearPaintsOnlyThePartOfTheRectangleInsideTheImage()
    {
        var image = new ScreenImage(4, 3, Enumerable.Repeat((byte)200, 4 * 3 * 4).ToArray());

        image.Clear(2, -5, 10, 7);

        for (var y = 0; y < 3; y++)
        {
            for (var x = 0; x < 4; x++)
            {
                Assert.Equal(x >= 2 && y < 2 ? ((byte)0, (byte)0, (byte)0) : ((byte)200, (byte)200, (byte)200), image.Pixel(x, y));
            }
        }
    }

    [Fact]
    public void FindsNothingWithoutAMinimap()
    {
        var sky = new ScreenImage(200, 200, Enumerable.Range(0, 200 * 200 * 4).Select(i => (byte)(i % 4 switch { 0 => 250, 1 => 170, 2 => 120, _ => 255 })).ToArray());

        Assert.Empty(MinimapPortalDetector.Detect(sky, 1));
    }
}
