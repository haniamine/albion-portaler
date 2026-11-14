using System.Text.Json;
using AlbionPortaler.Client.Models;
using AlbionPortaler.Client.Services;
using AlbionPortaler.Client.Services.Albion;
using Xunit;
using Xunit.Abstractions;

namespace AlbionPortaler.Client.Tests;

// Replays a real capture (raw-packets.jsonl from the client's debug mode, or any
// JSONL with capturedAt + payloadHex) through the scanner. Captures contain
// player data, so they are not committed: put one in Fixtures/local/ or point
// PORTALER_REPLAY_FILE at it. Without a capture this test does nothing.
public sealed class CaptureReplayTests
{
    private readonly ITestOutputHelper _output;

    public CaptureReplayTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void ReplayedCaptureProducesMapChanges()
    {
        var path = Environment.GetEnvironmentVariable("PORTALER_REPLAY_FILE")
            ?? Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Fixtures", "local", "raw-packets.jsonl");
        if (!File.Exists(path))
        {
            _output.WriteLine($"No capture at {path}; skipping replay.");
            return;
        }

        var parser = new AlbionMapPacketParser();
        var burstCounter = new PortalBurstCounter();
        var bursts = new List<PortalBurst>();
        var tracker = new MapTracker();
        var changes = new List<MapChange>();
        tracker.MapChanged += (_, change) => changes.Add(change);

        foreach (var line in File.ReadLines(path))
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            var payload = Convert.FromHexString(root.GetProperty("payloadHex").GetString() ?? "");
            var capturedAt = root.GetProperty("capturedAt").GetDateTime();

            var signals = parser.Parse(payload, capturedAt).Signals;
            foreach (var signal in signals)
            {
                tracker.Apply(signal);
            }

            if (burstCounter.Observe(payload, capturedAt, signals) is { } burst)
            {
                bursts.Add(burst);
            }
        }

        foreach (var burst in bursts)
        {
            _output.WriteLine($"{burst.JoinedAt:HH:mm:ss} joined {burst.ZoneId}: {burst.Messages} encrypted portal object(s)");
        }

        foreach (var change in changes)
        {
            var kind = change.IsWalkThrough ? "walked" : change.FromZoneId is null ? "located" : "teleported";
            _output.WriteLine($"{change.ObservedAt:HH:mm:ss} {kind,-10} {change.FromZoneId ?? "-"} -> {change.ToZoneId}");
        }

        _output.WriteLine($"Character: {tracker.CharacterName ?? "-"}");
        Assert.NotEmpty(changes);
        Assert.All(changes, change => Assert.NotEqual(change.FromZoneId, change.ToZoneId));
    }
}
