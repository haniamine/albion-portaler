using AlbionPortaler.Client.Models;
using AlbionPortaler.Client.Services;
using Xunit;

namespace AlbionPortaler.Client.Tests;

// Runs against a live web app: set PORTALER_API_URL (and PORTALER_ACCESS_KEY if
// the app uses one). Without it these tests do nothing. They create and delete
// their own portals between test road zones.
public sealed class ApiIntegrationTests
{
    private static readonly string? ApiUrl = Environment.GetEnvironmentVariable("PORTALER_API_URL");

    private static ClientSettings Settings => new()
    {
        ApiBaseUrl = ApiUrl ?? "",
        AccessKey = Environment.GetEnvironmentVariable("PORTALER_ACCESS_KEY") ?? ""
    };

    [Fact]
    public async Task ApiContractRoundTrip()
    {
        if (ApiUrl is null)
        {
            return;
        }

        using var api = new ApiClient();
        var report = new MapChangeReport { FromZoneId = "TNL-390", ToZoneId = "TNL-391", ObservedAt = DateTime.UtcNow, Character = "Tester" };

        var created = await api.ReportMapChangeAsync(Settings, report);
        Assert.True(created.Stored);
        var connection = Assert.IsType<PortalConnection>(created.Connection);
        Assert.False(connection.ExpiresKnown);
        Assert.InRange(connection.ExpiresAt!.Value - DateTime.UtcNow, TimeSpan.FromHours(23), TimeSpan.FromHours(24.1));

        try
        {
            var listed = await api.GetConnectionsAsync(Settings, "TNL-391");
            Assert.Contains(listed.Connections, item => item.Id == connection.Id);

            var updated = await api.UpdateConnectionAsync(Settings, connection.Id, 7, clearSize: false, timeLeftMinutes: 90);
            Assert.Equal(7, updated.Size);
            Assert.True(updated.ExpiresKnown);
            Assert.InRange(updated.ExpiresAt!.Value - DateTime.UtcNow, TimeSpan.FromMinutes(88), TimeSpan.FromMinutes(91));

            var cleared = await api.UpdateConnectionAsync(Settings, connection.Id, null, clearSize: true, timeLeftMinutes: null);
            Assert.Null(cleared.Size);

            // An exact closing time locks the portal until it closes.
            var locked = await Assert.ThrowsAsync<ApiClientException>(() => api.DeleteConnectionAsync(Settings, connection.Id));
            Assert.Equal(409, locked.StatusCode);

            var skipped = await api.ReportMapChangeAsync(Settings, new MapChangeReport { FromZoneId = "3007", ToZoneId = "3008", ObservedAt = DateTime.UtcNow });
            Assert.False(skipped.Stored);
        }
        finally
        {
            // Cannot be removed any more: let it close within a minute.
            await api.UpdateConnectionAsync(Settings, connection.Id, null, clearSize: false, timeLeftMinutes: 1);
        }
    }

    [Fact]
    public async Task MinimapPortalsStayUnknownUntilIdentified()
    {
        if (ApiUrl is null)
        {
            return;
        }

        using var api = new ApiClient();
        MinimapScanReport Scan(int icons) => new()
        {
            ZoneId = "TNL-398",
            ObservedAt = DateTime.UtcNow,
            Portals = Enumerable.Range(0, icons).Select(_ => new MinimapPortalReport()).ToList()
        };
        var identified = new List<PortalConnection>();

        try
        {
            Assert.Equal(3, (await api.ReportMinimapScanAsync(Settings, Scan(3))).UnknownPortals.Count);

            // Hovering a portal of the map identifies one of the three icons.
            var read = await api.ReportPortalsAsync(Settings, new PortalScanReport
            {
                ZoneId = "TNL-398",
                ObservedAt = DateTime.UtcNow,
                Portals = { new ScannedPortal { ToZoneId = "TNL-399", Size = 7, ExpiresAt = DateTime.UtcNow.AddHours(3) } }
            });
            identified.AddRange(read.Connections);

            // A new reading of the same minimap keeps only the two unknown ones.
            Assert.Equal(2, (await api.ReportMinimapScanAsync(Settings, Scan(3))).UnknownPortals.Count);

            identified.Add((await api.ReportMapChangeAsync(Settings, new MapChangeReport { FromZoneId = "TNL-398", ToZoneId = "TNL-400", ObservedAt = DateTime.UtcNow })).Connection!);
            identified.Add((await api.ReportMapChangeAsync(Settings, new MapChangeReport { FromZoneId = "TNL-398", ToZoneId = "TNL-391", ObservedAt = DateTime.UtcNow })).Connection!);
            Assert.Empty((await api.ReportMinimapScanAsync(Settings, Scan(3))).UnknownPortals);
        }
        finally
        {
            await api.ReportMinimapScanAsync(Settings, Scan(0));
            foreach (var connection in identified)
            {
                if (connection.ExpiresKnown)
                {
                    await api.UpdateConnectionAsync(Settings, connection.Id, null, clearSize: false, timeLeftMinutes: 1);
                }
                else
                {
                    await api.DeleteConnectionAsync(Settings, connection.Id);
                }
            }
        }
    }

    [Fact]
    public async Task EstimatedPortalCanBeRemoved()
    {
        if (ApiUrl is null)
        {
            return;
        }

        using var api = new ApiClient();
        var created = await api.ReportMapChangeAsync(Settings, new MapChangeReport { FromZoneId = "TNL-396", ToZoneId = "TNL-397", ObservedAt = DateTime.UtcNow });
        var connection = Assert.IsType<PortalConnection>(created.Connection);
        Assert.False(connection.ExpiresKnown);

        await api.DeleteConnectionAsync(Settings, connection.Id);

        var afterDelete = await api.GetConnectionsAsync(Settings, "TNL-397");
        Assert.DoesNotContain(afterDelete.Connections, item => item.Id == connection.Id);
    }

    [Fact]
    public async Task RoutesFollowStaticExitsAndPortals()
    {
        if (ApiUrl is null)
        {
            return;
        }

        using var api = new ApiClient();

        // Thetford (0000) has blue zones at its gates: one jump through a static exit.
        var blue = RouteQuery.Build(new RouteSettings { Objective = RouteQuery.Blue })!;
        var nearest = (await api.GetRoutesAsync(Settings, "0000", blue)).Routes;
        Assert.InRange(nearest.Count, 1, 3);
        var route = nearest[0];
        Assert.Equal(1, route.Hops);
        Assert.Equal(0, route.Dangerous);
        Assert.Null(route.ExpiresAt);
        Assert.Equal(new[] { "0000", route.TargetId }, route.Steps.Select(step => step.ZoneId));
        Assert.Null(route.Steps[0].Via);
        Assert.False(route.Steps[1].Via!.IsPortal);
        Assert.Equal(route.TargetId, route.NextZoneId);

        // "All within 2 jumps" lists more maps, none further than that.
        var reach = RouteQuery.Build(new RouteSettings { Objective = RouteQuery.Blue, Reach = true, MaxHops = 2 })!;
        var within = (await api.GetRoutesAsync(Settings, "0000", reach)).Routes;
        Assert.True(within.Count > nearest.Count);
        Assert.All(within, item => Assert.InRange(item.Hops, 0, 2));

        // A portal is a jump too, open until it closes.
        var created = await api.ReportMapChangeAsync(Settings, new MapChangeReport { FromZoneId = "TNL-396", ToZoneId = "TNL-397", ObservedAt = DateTime.UtcNow });
        var connection = Assert.IsType<PortalConnection>(created.Connection);
        try
        {
            var byPortal = Assert.Single((await api.GetRoutesAsync(Settings, "TNL-396", "zone=TNL-397")).Routes);
            var via = byPortal.Steps[1].Via!;
            Assert.True(via.IsPortal);
            Assert.Equal(connection.Id, via.ConnectionId);
            Assert.Equal(1, byPortal.Dangerous);
            Assert.True(byPortal.UnknownSize);
            Assert.False(byPortal.ExpiresKnown);
            Assert.InRange(byPortal.ExpiresAt!.Value - DateTime.UtcNow, TimeSpan.FromHours(23), TimeSpan.FromHours(24.1));

            // The portals-only list has it, and no static exit.
            var portals = await api.GetPortalsAsync(Settings);
            Assert.Contains(portals.Connections, item => item.Id == connection.Id);
            Assert.All(portals.Connections, item => Assert.True(item.IsPortal));
        }
        finally
        {
            await api.DeleteConnectionAsync(Settings, connection.Id);
        }

        var invalid = await Assert.ThrowsAsync<ApiClientException>(() => api.GetRoutesAsync(Settings, "0000", "kinds=purple"));
        Assert.Equal(400, invalid.StatusCode);
    }

    [Fact]
    public async Task WalkingThroughAPortalReachesTheWebApp()
    {
        if (ApiUrl is null)
        {
            return;
        }

        using var log = new LogService();
        var settings = new SettingsService(log);
        settings.Current.ApiBaseUrl = ApiUrl;
        settings.Current.AccessKey = Settings.AccessKey;
        var tracker = new MapTracker();
        using var scanner = new PortalScanner(TestData.Zones, tracker, log);
        using var api = new ApiClient();
        using var sync = new PortalSyncService(settings, api, TestData.Zones, tracker, scanner, log);
        sync.Start();

        tracker.Apply(new MapPacketSignal(MapSignalKind.Joined, "TNL-392", "Tester", DateTime.UtcNow));
        tracker.Apply(new MapPacketSignal(MapSignalKind.WalkedThrough, "TNL-393", null, DateTime.UtcNow));

        var deadline = DateTime.UtcNow.AddSeconds(15);
        while ((sync.LastUsedPortal is null || sync.CurrentZoneConnections.Count == 0) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(100);
        }

        var portal = Assert.IsType<PortalConnection>(sync.LastUsedPortal);
        try
        {
            Assert.True(portal.Touches("TNL-392") && portal.Touches("TNL-393"));
            Assert.Equal("Tester", portal.ReportedBy);
            Assert.Contains(sync.CurrentZoneConnections, item => item.Id == portal.Id);
            Assert.True(sync.IsApiOnline);
            Assert.Equal(0, sync.PendingReports);
        }
        finally
        {
            await sync.DeletePortalAsync(portal.Id);
        }
    }

    [Fact]
    public async Task WalkedStaticExitsRemainUntilDeleted()
    {
        if (ApiUrl is null)
        {
            return;
        }

        using var api = new ApiClient();
        var walked = await api.ReportMapChangeAsync(Settings, new MapChangeReport { FromZoneId = "2305", ToZoneId = "2326", ObservedAt = DateTime.UtcNow.AddHours(-2), Character = "Tester" });

        var exit = Assert.IsType<PortalConnection>(walked.Connection);
        try
        {
            Assert.Equal("exit", exit.Kind);
            Assert.Null(exit.ExpiresAt);
            var listed = await api.GetConnectionsAsync(Settings, "2326");
            Assert.Contains(listed.Connections, item => item.Id == exit.Id && item.Kind == "exit");

            // Static exits never expire.
            var listedAgain = await api.GetConnectionsAsync(Settings, "2326");
            Assert.Contains(listedAgain.Connections, item => item.Id == exit.Id && item.Kind == "exit");
        }
        finally
        {
            await api.DeleteConnectionAsync(Settings, exit.Id);
        }
    }

    [Fact]
    public async Task PortalsAnnouncedInAMapAreStoredWithTheirTimer()
    {
        if (ApiUrl is null)
        {
            return;
        }

        using var api = new ApiClient();
        var expiresAt = DateTime.UtcNow.AddHours(2);
        var scan = await api.ReportPortalsAsync(Settings, new PortalScanReport
        {
            ZoneId = "TNL-394",
            ObservedAt = DateTime.UtcNow,
            Character = "Tester",
            Portals =
            {
                new ScannedPortal { ToZoneId = "TNL-395", Size = 20, SlotsLeft = 12, ExpiresAt = expiresAt },
                new ScannedPortal { ToZoneId = "3004" }
            }
        });

        Assert.Equal((1, 1), (scan.Stored, scan.Skipped));
        var connection = Assert.Single(scan.Connections);
        try
        {
            Assert.Equal((20, 12, true, 0, "scan"), (connection.Size, connection.SlotsLeft, connection.ExpiresKnown, connection.TimesSeen, connection.Source));
            Assert.InRange(connection.ExpiresAt!.Value - expiresAt, TimeSpan.FromSeconds(-1), TimeSpan.FromSeconds(1));

            // Walking through it later counts a use, keeps the timer and size, and updates the slots.
            var walked = await api.ReportMapChangeAsync(Settings, new MapChangeReport { FromZoneId = "TNL-394", ToZoneId = "TNL-395", ObservedAt = DateTime.UtcNow, SlotsLeft = 11 });
            Assert.False(walked.IsNew);
            Assert.Equal((20, 11, true, 1), (walked.Connection!.Size, walked.Connection.SlotsLeft, walked.Connection.ExpiresKnown, walked.Connection.TimesSeen));
        }
        finally
        {
            // The timer read in game locks it against removal: let it close within a minute.
            await api.UpdateConnectionAsync(Settings, connection.Id, null, clearSize: false, timeLeftMinutes: 1);
        }
    }
}
