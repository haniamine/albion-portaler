using Albion.Network;

namespace AlbionPortaler.Client.Services.Albion;

// ChangeCluster response: p0 is the destination cluster index ("TNL-168", "3004").
// When it answers our own ChangeCluster request (walking through an exit or a
// portal) the server echoes the request id in p255. Server-initiated moves such
// as city travel or respawns arrive without it.
public sealed class AlbionChangeClusterResponse : BaseOperation
{
    public AlbionChangeClusterResponse(Dictionary<byte, object> parameters)
        : base(parameters)
    {
        ClusterIndex = PhotonParameters.ReadString(parameters, 0);
        RequestId = PhotonParameters.ReadInteger(parameters, 255);
    }

    public string? ClusterIndex { get; }
    public long? RequestId { get; }
    public bool AnswersOwnRequest => RequestId.HasValue;
}

// Join response, sent once the client is connected to the new cluster's server.
public sealed class AlbionJoinResponse : BaseOperation
{
    public AlbionJoinResponse(Dictionary<byte, object> parameters)
        : base(parameters)
    {
        CharacterName = PhotonParameters.ReadString(parameters, 2);
        ClusterIndex = PhotonParameters.ReadString(parameters, 8);
    }

    public string? CharacterName { get; }
    public string? ClusterIndex { get; }
}

public sealed class AlbionResponseHandler<TOperation> : ResponsePacketHandler<TOperation>
    where TOperation : BaseOperation
{
    private readonly Action<TOperation> _onResponse;

    public AlbionResponseHandler(int operationCode, Action<TOperation> onResponse)
        : base(operationCode)
    {
        _onResponse = onResponse;
    }

    protected override Task OnActionAsync(TOperation value)
    {
        _onResponse(value);
        return Task.CompletedTask;
    }
}

// Sees every packet of one kind and passes it on, so debug capture never hides
// packets from the typed handlers further down the chain.
public sealed class AlbionPacketObserver<TPacket> : PacketHandler<TPacket>
{
    private readonly Action<TPacket> _onPacket;

    public AlbionPacketObserver(Action<TPacket> onPacket)
    {
        _onPacket = onPacket;
    }

    protected override Task OnHandleAsync(TPacket packet)
    {
        _onPacket(packet);
        return NextAsync(packet!);
    }
}
