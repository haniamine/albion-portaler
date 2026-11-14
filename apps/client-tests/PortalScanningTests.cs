using AlbionPortaler.Client.Models;
using AlbionPortaler.Client.Services;
using AlbionPortaler.Client.Services.Tooltips;
using Windows.Graphics.Imaging;
using Windows.Security.Cryptography;
using Windows.Storage;
using Xunit;

namespace AlbionPortaler.Client.Tests;

public sealed class PortalScanningTests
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
    public async Task ReaderReadsDestinationSlotsAndTimerFromATooltip()
    {
        var reader = PortalTooltipReader.TryCreate(TestData.Zones);
        Assert.NotNull(reader);
        var image = await LoadFixtureAsync("portal-tooltip.png");

        var bar = Assert.Single(PortalTooltipReader.FindSlotBars(image));
        Assert.InRange((double)bar.FilledWidth / bar.Width, 0.8, 0.9);

        // Seen from Fasos-Ayiotum (TNL-073): the portal leads to Casos-Ayosrom (TNL-065).
        var tooltip = await reader.ReadAsync(image, "TNL-073");

        Assert.Equal(new PortalTooltip("TNL-065", 7, 6, new TimeSpan(9, 50, 0)), tooltip);
    }

    [Fact]
    public async Task ReaderIgnoresScreensWithoutATooltip()
    {
        var reader = PortalTooltipReader.TryCreate(TestData.Zones)!;
        var plain = new ScreenImage(400, 300, Enumerable.Repeat((byte)60, 400 * 300 * 4).ToArray());

        Assert.Empty(PortalTooltipReader.FindSlotBars(plain));
        Assert.Null(await reader.ReadAsync(plain, "TNL-073"));
    }

    [Fact]
    public void ParserReadsSlotsEvenWhenTheSlashIsMisread()
    {
        Assert.Equal((6, 7), PortalTooltipParser.ParseSlots("6/7"));
        Assert.Equal((6, 7), PortalTooltipParser.ParseSlots("Q 617"));
        Assert.Equal((11, 20), PortalTooltipParser.ParseSlots("11 / 20"));
        Assert.Equal((1, 2), PortalTooltipParser.ParseSlots("112"));
        Assert.Null(PortalTooltipParser.ParseSlots("9/7"));
        Assert.Null(PortalTooltipParser.ParseSlots("04:45"));
    }

    [Fact]
    public void ParserTakesTheDurationAfterClosesIn()
    {
        var timers = new[] { new OcrLine("5 47 s X", 40, 220, 200, 30), new OcrLine("9 h 50 m", 690, 220, 160, 30) };
        var labels = new[] { new OcrLine("to use5 m 47 s X Closes in", 60, 220, 560, 30) };

        Assert.Equal(new TimeSpan(9, 50, 0), PortalTooltipParser.FindClosesIn(timers, labels));

        // Without the label, the rightmost duration; "Free to use" sits on the left.
        var both = new[] { new OcrLine("Free to use 5 m 47 s", 0, 0, 300, 30), new OcrLine("45 m 12 s", 500, 0, 120, 30) };
        Assert.Equal(new TimeSpan(0, 45, 12), PortalTooltipParser.FindClosesIn(both, Array.Empty<OcrLine>()));
        Assert.Null(PortalTooltipParser.FindClosesIn(new[] { new OcrLine("+ 04:45", 0, 0, 100, 30) }, Array.Empty<OcrLine>()));
    }

    [Fact]
    public void ParserReadsTimersWithMisreadDigits()
    {
        TimeSpan? Read(string text) => PortalTooltipParser.FindClosesIn(new[] { new OcrLine(text, 600, 0, 200, 30) }, Array.Empty<OcrLine>());

        Assert.Equal(new TimeSpan(1, 24, 0), Read("lh 24m"));
        Assert.Equal(new TimeSpan(1, 24, 0), Read("I h 24 m"));
        Assert.Equal(new TimeSpan(1, 24, 0), Read("|h 24m"));
        Assert.Equal(new TimeSpan(10, 5, 0), Read("lOh 5m"));
        Assert.Equal(new TimeSpan(0, 20, 7), Read("2O m 7 s"));
        Assert.Equal(new TimeSpan(9, 50, 0), Read("Closes in 9 h 50 m"));
    }

    [Fact]
    public async Task ScannerOnlyTrustsATimerTwoReadingsAgreeOn()
    {
        using var log = new LogService();
        var tracker = new MapTracker();
        using var scanner = new PortalScanner(TestData.Zones, tracker, log);
        var results = new List<PortalScanResult>();
        var detected = new SemaphoreSlim(0);
        scanner.PortalsDetected += (_, result) => { results.Add(result); detected.Release(); };
        var now = DateTime.UtcNow;
        tracker.Apply(new MapPacketSignal(MapSignalKind.Joined, "TNL-073", "Tester", now));

        // One reading alone is not trusted.
        scanner.Observe(new PortalTooltip("TNL-065", 7, 7, new TimeSpan(1, 24, 0)), now);
        Assert.Null(Assert.Single(scanner.CurrentPortals).ExpiresAt);

        // A second one a few seconds later, a minute rounded off: confirmed.
        scanner.Observe(new PortalTooltip("TNL-065", 7, 7, new TimeSpan(1, 23, 0)), now.AddSeconds(14));
        Assert.Equal(now.AddSeconds(14) + new TimeSpan(1, 23, 0), Assert.Single(scanner.CurrentPortals).ExpiresAt);

        // An hour dropped by the OCR does not replace it.
        scanner.Observe(new PortalTooltip("TNL-065", 7, 7, TimeSpan.FromMinutes(24)), now.AddSeconds(20));
        Assert.Equal(now.AddSeconds(14) + new TimeSpan(1, 23, 0), Assert.Single(scanner.CurrentPortals).ExpiresAt);

        Assert.True(await detected.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(now.AddSeconds(14) + new TimeSpan(1, 23, 0), results.Last().Portals.Single().ExpiresAt);
    }

    [Fact]
    public void ParserMatchesMisreadZoneNames()
    {
        var lines = new[] { new OcrLine("Rood of Avalon to", 0, 0, 100, 10), new OcrLine("casos_Ayosrom", 0, 12, 100, 10) };

        Assert.Equal("TNL-065", PortalTooltipParser.FindDestination(lines, TestData.Zones, "TNL-073"));
        Assert.Equal("TNL-065", TestData.Zones.MatchPortalZoneName("Casos-Ayosrorn"));

        // The current map is not a destination, and a city never is.
        Assert.Null(PortalTooltipParser.FindDestination(lines, TestData.Zones, "TNL-065"));
        Assert.Null(TestData.Zones.MatchPortalZoneName("Martlock"));
    }

    [Fact]
    public async Task ScannerReportsTooltipReadingsAsOneBatchAndResendsChanges()
    {
        using var log = new LogService();
        var tracker = new MapTracker();
        using var scanner = new PortalScanner(TestData.Zones, tracker, log);
        var results = new List<PortalScanResult>();
        var detected = new SemaphoreSlim(0);
        scanner.PortalsDetected += (_, result) => { results.Add(result); detected.Release(); };
        var now = DateTime.UtcNow;

        tracker.Apply(new MapPacketSignal(MapSignalKind.Joined, "TNL-073", "Tester", now));
        scanner.Observe(new PortalTooltip("TNL-065", 7, 6, TimeSpan.FromHours(9)), now);
        scanner.Observe(new PortalTooltip("TNL-065", 7, 6, TimeSpan.FromHours(9)), now);
        scanner.Observe(new PortalTooltip("1323", null, null, null), now);
        scanner.Observe(new PortalTooltip("3004", null, null, null), now);
        Assert.True(await detected.WaitAsync(TimeSpan.FromSeconds(5)));

        var first = Assert.Single(results);
        Assert.Equal("TNL-073", first.ZoneId);
        Assert.Equal(new[] { "1323", "TNL-065" }, first.Portals.Select(portal => portal.DestinationZoneId).Order());
        var casos = first.Portals.Single(portal => portal.DestinationZoneId == "TNL-065");
        Assert.Equal((7, 6, now.AddHours(9)), (casos.Size, casos.SlotsLeft, casos.ExpiresAt));

        // Same reading again: nothing new. A slot used: sent again, keeping what the new reading missed.
        scanner.Observe(new PortalTooltip("TNL-065", 7, 6, TimeSpan.FromHours(9)), now);
        scanner.Observe(new PortalTooltip("TNL-065", null, 5, null), now.AddSeconds(30));
        Assert.True(await detected.WaitAsync(TimeSpan.FromSeconds(5)));

        var update = Assert.Single(results[1].Portals);
        Assert.Equal((7, 5, now.AddHours(9)), (update.Size, update.SlotsLeft, update.ExpiresAt));
    }

    [Fact]
    public void WalkingThroughKeepsTheReadingOfThePortalUsed()
    {
        using var log = new LogService();
        var tracker = new MapTracker();
        using var scanner = new PortalScanner(TestData.Zones, tracker, log);
        var results = new List<PortalScanResult>();
        scanner.PortalsDetected += (_, result) => results.Add(result);
        var now = DateTime.UtcNow;

        tracker.Apply(new MapPacketSignal(MapSignalKind.Joined, "TNL-073", "Tester", now));
        scanner.Observe(new PortalTooltip("TNL-065", 2, 1, TimeSpan.FromHours(4)), now);
        scanner.Observe(new PortalTooltip("TNL-065", 2, 1, TimeSpan.FromHours(4)), now.AddSeconds(1));
        tracker.Apply(new MapPacketSignal(MapSignalKind.WalkedThrough, "TNL-065", null, now));

        var result = Assert.Single(results);
        Assert.Equal("TNL-073", result.ZoneId);
        Assert.Empty(scanner.CurrentPortals);

        var used = scanner.TakeUsedPortal("TNL-073", "TNL-065");
        Assert.Equal((2, 1, now.AddSeconds(1).AddHours(4)), (used?.Size, used?.SlotsLeft, used?.ExpiresAt));
        Assert.Null(scanner.TakeUsedPortal("TNL-073", "TNL-065"));
    }
}
