using AlbionDataAvalonia.Shared;
using AlbionPortaler.Client.Models;
using AlbionPortaler.Client.Services;
using AlbionPortaler.Client.Services.Albion;
using AlbionPortaler.Client.UI;
using Xunit;

namespace AlbionPortaler.Client.Tests;

public sealed class MapScanningTests
{
    private const short ChangeCluster = (short)OperationCodes.ChangeCluster;
    private const short Join = (short)OperationCodes.Join;
    private static readonly DateTime CapturedAt = new(2026, 10, 31, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ChangeClusterAnsweringOwnRequestIsAWalkThrough()
    {
        var parser = new AlbionMapPacketParser();
        var packet = PhotonPacketBuilder.Response(ChangeCluster, (0, "TNL-001"), (255, (short)799));

        var signal = Assert.Single(parser.Parse(packet, CapturedAt).Signals);

        Assert.Equal(new MapPacketSignal(MapSignalKind.WalkedThrough, "TNL-001", null, CapturedAt), signal);
    }

    [Fact]
    public void ChangeClusterPushedByServerIsATeleport()
    {
        var parser = new AlbionMapPacketParser();
        var packet = PhotonPacketBuilder.Response(ChangeCluster, (0, "2000"));

        var signal = Assert.Single(parser.Parse(packet, CapturedAt).Signals);

        Assert.Equal(MapSignalKind.Teleported, signal.Kind);
        Assert.Equal("2000", signal.ZoneId);
    }

    [Fact]
    public void JoinResponseCarriesZoneAndCharacter()
    {
        var parser = new AlbionMapPacketParser();
        var packet = PhotonPacketBuilder.Response(Join, (2, "Tester"), (8, "TNL-168"), (255, (short)30));

        var signal = Assert.Single(parser.Parse(packet, CapturedAt).Signals);

        Assert.Equal(new MapPacketSignal(MapSignalKind.Joined, "TNL-168", "Tester", CapturedAt), signal);
    }

    [Fact]
    public void OtherPacketsAndGarbageProduceNoSignals()
    {
        var parser = new AlbionMapPacketParser();
        var request = PhotonPacketBuilder.Request(ChangeCluster, (0, 5), (255, (short)799));

        Assert.Empty(parser.Parse(request, CapturedAt).Signals);
        Assert.Empty(parser.Parse(new byte[] { 1, 2, 3 }, CapturedAt).Signals);
        Assert.Empty(parser.Parse(Enumerable.Repeat((byte)0xFF, 64).ToArray(), CapturedAt).Signals);
    }

    [Fact]
    public void DebugCaptureKeepsMapPacketsOnlyWhenEnabled()
    {
        var parser = new AlbionMapPacketParser();
        var request = PhotonPacketBuilder.Request(ChangeCluster, (0, 5), (255, (short)799));

        Assert.Empty(parser.Parse(request, CapturedAt, collectDebugPackets: false).DecodedPackets);
        var decoded = Assert.Single(parser.Parse(request, CapturedAt, collectDebugPackets: true).DecodedPackets);
        Assert.Equal(("request", "ChangeCluster"), (decoded.PacketType, decoded.Name));
    }

    [Fact]
    public void TrackerReportsWalkThroughsAndIgnoresRepeats()
    {
        var tracker = new MapTracker();
        var changes = new List<MapChange>();
        tracker.MapChanged += (_, change) => changes.Add(change);

        tracker.Apply(new MapPacketSignal(MapSignalKind.Joined, "TNL-168", "Tester", CapturedAt));
        tracker.Apply(new MapPacketSignal(MapSignalKind.WalkedThrough, "TNL-001", null, CapturedAt));
        tracker.Apply(new MapPacketSignal(MapSignalKind.Joined, "TNL-001", "Tester", CapturedAt));
        tracker.Apply(new MapPacketSignal(MapSignalKind.WalkedThrough, "TNL-001", null, CapturedAt));
        tracker.Apply(new MapPacketSignal(MapSignalKind.Teleported, "3003", null, CapturedAt));

        Assert.Equal(
            new[]
            {
                new MapChange(null, "TNL-168", false, CapturedAt, "Tester"),
                new MapChange("TNL-168", "TNL-001", true, CapturedAt, "Tester"),
                new MapChange("TNL-001", "3003", false, CapturedAt, "Tester")
            },
            changes);
        Assert.Equal("3003", tracker.CurrentZoneId);
    }

    [Fact]
    public void TrackerRemembersTheMapWalkedInFromButNotAfterATeleport()
    {
        var tracker = new MapTracker();
        tracker.Apply(new MapPacketSignal(MapSignalKind.Joined, "TNL-168", "Tester", CapturedAt));
        Assert.Null(tracker.CameFromZoneId);

        tracker.Apply(new MapPacketSignal(MapSignalKind.WalkedThrough, "TNL-001", null, CapturedAt));
        tracker.Apply(new MapPacketSignal(MapSignalKind.Joined, "TNL-001", "Tester", CapturedAt));
        Assert.Equal("TNL-168", tracker.CameFromZoneId);

        tracker.Apply(new MapPacketSignal(MapSignalKind.Teleported, "3003", null, CapturedAt));
        Assert.Null(tracker.CameFromZoneId);
    }

    [Theory]
    [InlineData("TNL-168", "TNL-001", true)]
    [InlineData("TNL-001", "2305", true)]
    [InlineData("TNL-999", "TNL-998", true)]
    [InlineData("3007", "3008", false)]
    [InlineData("2305", "2326", false)]
    [InlineData("TNL-001", "3004", false)]
    [InlineData("TNL-168", "@HIDEOUT@TNL-168@93549744-1340-4360-b7bb-0b9487744c63", false)]
    [InlineData("TNL-001", "TNL-001", false)]
    public void OnlyPortalsTouchingTheRoadsAreMapped(string from, string to, bool expected)
    {
        Assert.Equal(expected, TestData.Zones.IsRoadConnection(from, to));
    }

    [Theory]
    [InlineData("1323", "4335", true)] // Westweald Thicket → Frostbite Mountain (black zones)
    [InlineData("3320", "3301", true)] // Windgrass Gully → Martlock Portal (city gate)
    [InlineData("2305", "2326", true)]
    [InlineData("1323", "3320", false)] // not neighbors
    [InlineData("3004", "3008", false)] // inside a city
    [InlineData("TNL-065", "TNL-073", false)] // the Roads only have portals
    [InlineData("TNL-073", "1323", false)]
    public void WalkedStaticExitsNeedNeighboringOpenWorldZones(string from, string to, bool expected)
    {
        Assert.Equal(expected, TestData.Zones.IsStaticExit(from, to));
    }

    [Fact]
    public void InstanceIdsGetReadableNames()
    {
        Assert.Equal("Qiient-Et-Tertum", TestData.Zones.DisplayName("TNL-168"));
        Assert.Equal("Hideout · Qiient-Et-Tertum", TestData.Zones.DisplayName("@HIDEOUT@TNL-168@93549744-1340-4360-b7bb-0b9487744c63"));
    }

    [Theory]
    [InlineData("3:12", 192)]
    [InlineData("3h12", 192)]
    [InlineData("3h 12m", 192)]
    [InlineData("45m", 45)]
    [InlineData("192", 192)]
    [InlineData("0:00", null)]
    [InlineData("25:00", null)]
    [InlineData("soon", null)]
    public void ParsesTimeLeftLikeTheWebApp(string input, int? expectedMinutes)
    {
        Assert.Equal(expectedMinutes, PortalFormat.ParseTimeLeft(input));
    }

    [Fact]
    public void EstimatedExpiryIsShownAsAnUpperBound()
    {
        var now = CapturedAt;
        var estimated = new PortalConnection { ExpiresAt = now.AddHours(20.5), ExpiresKnown = false };
        var known = new PortalConnection { ExpiresAt = now.AddMinutes(192), ExpiresKnown = true };

        Assert.Equal("≤ 21h", PortalFormat.TimeLeftLabel(estimated, now));
        Assert.Equal("3h 12m", PortalFormat.TimeLeftLabel(known, now));
    }
}
