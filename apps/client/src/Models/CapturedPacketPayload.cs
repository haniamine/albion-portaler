namespace AlbionPortaler.Client.Models;

public sealed class CapturedPacketPayload
{
    public int SourcePort { get; init; }
    public int DestinationPort { get; init; }
    public byte[] Payload { get; init; } = Array.Empty<byte>();
    public DateTime CapturedAt { get; init; } = DateTime.UtcNow;
}
