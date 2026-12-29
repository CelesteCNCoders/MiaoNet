using System.Collections.Immutable;
using MiaoNet.Shared;

namespace MiaoNet.Server;

internal sealed class ServerAdministration : IServerAdministration
{
    private readonly ServerState serverState;
    private readonly ServerPacketBroadcaster broadcaster;

    public ServerAdministration(ServerState serverState, ServerPacketBroadcaster broadcaster)
    {
        this.serverState = serverState;
        this.broadcaster = broadcaster;
    }

    public int OnlinePlayersCount => serverState.Players.Count;

    public bool KickPlayer(int playerID, string reason)
    {
        if (!serverState.Players.TryGetValue(playerID, out var player))
            return false;
        player.Endpoint.Disconnect(DisconnectReason.Kicked, reason);
        return true;
    }

    public void KickByAuthID(int authID, string reason)
    {
        foreach (var player in serverState.Players.Values)
            if (player.Info.AuthID == authID)
                player.Endpoint.Disconnect(DisconnectReason.Kicked, reason);
    }

    public ServerStatusSnapshot GetStatusSnapshot()
    {
        using var statusLock = serverState.StateLock.AcquireReadLock();
        return new(
            serverState.Players.Count,
            serverState.Channels.Select(static channel => new ServerStatusSnapshot.Channel(
                channel.Key,
                channel.Value.Info.Name,
                channel.Value.IsPrivate,
                channel.Value.Players.Select(static player => new ServerStatusSnapshot.Player(
                    player.ID,
                    player.Info.Name,
                    player.Location.ToString()
                )).ToImmutableArray()
            )).ToImmutableArray()
        );
    }

    public void Announce(string message)
    {
        PacketChatMessage packet = new(DateTime.UtcNow, ChatMessageType.Server, null, null, message);
        broadcaster.Queue(packet, serverState.Players.Values);
    }
}
