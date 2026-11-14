namespace AlbionPortaler.Client.Models;

public sealed class CaptureStatusSnapshot
{
    public bool IsNpcapInstalled { get; init; }
    public bool IsCapturing { get; init; }
    public string? AdapterLabel { get; init; }
    public long PacketsCaptured { get; init; }
    public long AlbionPackets { get; init; }
    public long ParseErrors { get; init; }
    public string? LastError { get; init; }
}
