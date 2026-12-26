using System.Collections.Immutable;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging;

namespace MiaoNet.Server;

internal sealed class ServerAdministration : IServerAdministration
{
    private readonly ServerState serverState;
    private readonly ServerPacketBroadcaster broadcaster;
    private readonly ILogger<ServerAdministration> logger;

    public ServerAdministration(ServerState serverState, ServerPacketBroadcaster broadcaster, ILogger<ServerAdministration> logger)
    {
        this.serverState = serverState;
        this.broadcaster = broadcaster;
        this.logger = logger;
        logger.LogInformation(AppEvents.Server, "Client frame tick rate is {TickRate} Hz, cross-room tick rate is {CrossRoomTickRate} Hz.",
            serverState.TickRate, serverState.CrossRoomTickRate);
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
            serverState.TickRate,
            serverState.CrossRoomTickRate,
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

    public bool TrySetTickRate(int tickRate)
    {
        if (!PacketTickRate.IsValid(tickRate))
            return false;

        // Serialize broadcasts with registration so a joining client cannot miss an update.
        using var stateLock = serverState.StateLock.AcquireWriteLock();
        if (serverState.TickRate != tickRate)
        {
            serverState.TickRate = tickRate;
            broadcaster.Queue(new PacketTickRate(tickRate), serverState.Players.Values);
            logger.LogInformation(AppEvents.Server, "Client frame tick rate changed to {TickRate} Hz.", tickRate);
        }
        return true;
    }

    public bool TrySetCrossRoomTickRate(int crossRoomTickRate)
    {
        if (!PacketTickRate.IsValid(crossRoomTickRate))
            return false;

        using var stateLock = serverState.StateLock.AcquireWriteLock();
        if (serverState.CrossRoomTickRate != crossRoomTickRate)
        {
            serverState.CrossRoomTickRate = crossRoomTickRate;
            logger.LogInformation(AppEvents.Server, "Cross-room tick rate changed to {CrossRoomTickRate} Hz.", crossRoomTickRate);
        }
        return true;
    }

    public void Announce(string message)
    {
        PacketChatMessage packet = new(DateTime.UtcNow, ChatMessageType.Server, null, null, message);
        broadcaster.Queue(packet, serverState.Players.Values);
    }
}
