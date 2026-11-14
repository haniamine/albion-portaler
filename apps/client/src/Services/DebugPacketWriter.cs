using System.Text.Json;
using AlbionPortaler.Client.Models;
using AlbionPortaler.Client.Services.Albion;

namespace AlbionPortaler.Client.Services;

// Opt-in debug capture. raw-packets.jsonl keeps every Albion payload (it can be
// replayed by the client tests); map-packets.jsonl keeps the decoded map messages.
public sealed class DebugPacketWriter
{
    private readonly LogService _logService;
    private bool _announced;

    public DebugPacketWriter(LogService logService)
    {
        _logService = logService;
    }

    public async Task WriteAsync(
        CapturedPacketPayload packet,
        IReadOnlyList<DecodedMapPacket> decodedPackets,
        CancellationToken cancellationToken)
    {
        AppPaths.EnsureDebugDirectory();
        if (!_announced)
        {
            _announced = true;
            _logService.Information($"Debug capture is on. Writing packets to {AppPaths.DebugDirectory}");
        }

        var rawLine = JsonSerializer.Serialize(new
        {
            capturedAt = packet.CapturedAt,
            sourcePort = packet.SourcePort,
            destinationPort = packet.DestinationPort,
            payloadHex = Convert.ToHexString(packet.Payload)
        }, JsonDefaults.Options);
        await File.AppendAllTextAsync(AppPaths.RawPacketsPath, rawLine + Environment.NewLine, cancellationToken);

        if (decodedPackets.Count == 0)
        {
            return;
        }

        var decodedLines = decodedPackets.Select(decoded => JsonSerializer.Serialize(new
        {
            capturedAt = packet.CapturedAt,
            decoded.PacketType,
            decoded.Code,
            decoded.Name,
            decoded.Parameters
        }, JsonDefaults.Options));
        await File.AppendAllLinesAsync(AppPaths.MapPacketsPath, decodedLines, cancellationToken);
    }
}
