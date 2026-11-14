using Albion.Network;
using AlbionDataAvalonia.Shared;
using AlbionPortaler.Client.Models;

namespace AlbionPortaler.Client.Services.Albion;

// Feeds Photon payloads through Albion.Network and keeps only map changes.
// (Roads portal objects arrive encrypted, so they are read from their tooltips instead.)
// Use one instance per capture device: Photon fragments are reassembled per stream.
public sealed class AlbionMapPacketParser
{
    private static readonly HashSet<short> DebugOperationCodes = new()
    {
        (short)OperationCodes.Join,
        (short)OperationCodes.ChangeCluster,
        (short)OperationCodes.GetGameServerByCluster,
        (short)OperationCodes.GetClusterData,
        (short)OperationCodes.UsePortalEntrance
    };

    // Exit and portal events of the current map, kept in the debug file.
    private static readonly HashSet<short> DebugEventCodes = new()
    {
        (short)EventCodes.NewExit,
        (short)EventCodes.NewTunnelExit,
        (short)EventCodes.NewTunnelExitTemp,
        (short)EventCodes.NewPortalEntrance,
        (short)EventCodes.NewPortalExit,
        (short)EventCodes.ExitEnterStart,
        (short)EventCodes.ExitEnterFinished,
        (short)EventCodes.ExitUsed,
        (short)EventCodes.ClusterInfoUpdate
    };

    private readonly IPhotonReceiver _receiver;
    private readonly List<MapPacketSignal> _signals = new();
    private readonly List<DecodedMapPacket> _decodedPackets = new();
    private DateTime _capturedAt;
    private bool _collectDebugPackets;

    public AlbionMapPacketParser()
    {
        _receiver = ReceiverBuilder.Create()
            .AddResponseHandler(new AlbionResponseHandler<AlbionChangeClusterResponse>(
                (int)OperationCodes.ChangeCluster,
                OnChangeCluster))
            .AddResponseHandler(new AlbionResponseHandler<AlbionJoinResponse>(
                (int)OperationCodes.Join,
                OnJoin))
            .AddHandler(new AlbionPacketObserver<RequestPacket>(packet =>
                CollectDebugPacket("request", packet.OperationCode, packet.Parameters, isEvent: false)))
            .AddHandler(new AlbionPacketObserver<ResponsePacket>(packet =>
                CollectDebugPacket("response", packet.OperationCode, packet.Parameters, isEvent: false)))
            .AddHandler(new AlbionPacketObserver<EventPacket>(packet =>
                CollectDebugPacket("event", packet.EventCode, packet.Parameters, isEvent: true)))
            .Build();
    }

    public MapParseResult Parse(byte[] payload, DateTime capturedAt, bool collectDebugPackets = false)
    {
        _signals.Clear();
        _decodedPackets.Clear();
        _capturedAt = capturedAt;
        _collectDebugPackets = collectDebugPackets;

        string? error = null;
        try
        {
            _receiver.ReceivePacket(payload);
        }
        catch (Exception exception)
        {
            // Unknown or partial messages are common; the rest of the stream stays usable.
            error = $"{exception.GetType().Name}: {exception.Message}";
        }

        return new MapParseResult(_signals.ToArray(), _decodedPackets.ToArray(), error);
    }

    private void OnChangeCluster(AlbionChangeClusterResponse response)
    {
        if (response.ClusterIndex is null)
        {
            return;
        }

        var kind = response.AnswersOwnRequest ? MapSignalKind.WalkedThrough : MapSignalKind.Teleported;
        _signals.Add(new MapPacketSignal(kind, response.ClusterIndex, null, _capturedAt));
    }

    private void OnJoin(AlbionJoinResponse response)
    {
        if (response.ClusterIndex is null)
        {
            return;
        }

        _signals.Add(new MapPacketSignal(MapSignalKind.Joined, response.ClusterIndex, response.CharacterName, _capturedAt));
    }

    private void CollectDebugPacket(string packetType, short code, Dictionary<byte, object> parameters, bool isEvent)
    {
        if (!_collectDebugPackets || !(isEvent ? DebugEventCodes : DebugOperationCodes).Contains(code))
        {
            return;
        }

        var name = isEvent ? ((EventCodes)code).ToString() : ((OperationCodes)code).ToString();
        _decodedPackets.Add(new DecodedMapPacket(
            packetType,
            code,
            name,
            AlbionDebugValueFormatter.FormatParameters(parameters)));
    }
}

public sealed record DecodedMapPacket(
    string PacketType,
    short Code,
    string Name,
    IReadOnlyDictionary<string, object?> Parameters);

public sealed record MapParseResult(
    IReadOnlyList<MapPacketSignal> Signals,
    IReadOnlyList<DecodedMapPacket> DecodedPackets,
    string? Error);
