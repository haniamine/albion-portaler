namespace AlbionPortaler.Client.Models;

public enum MapSignalKind
{
    // ChangeCluster response to our own request: the player walked through an exit or portal.
    WalkedThrough,

    // ChangeCluster response pushed by the server (travel, respawn, teleports).
    Teleported,

    // Join response after connecting to a cluster's game server.
    Joined
}

public sealed record MapPacketSignal(
    MapSignalKind Kind,
    string ZoneId,
    string? CharacterName,
    DateTime ObservedAt);

public sealed record MapChange(
    string? FromZoneId,
    string ToZoneId,
    bool IsWalkThrough,
    DateTime ObservedAt,
    string? CharacterName);
