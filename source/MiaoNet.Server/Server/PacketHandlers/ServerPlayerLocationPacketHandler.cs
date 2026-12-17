using System.Diagnostics;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MiaoNet.Server;

internal sealed class ServerPlayerLocationPacketHandler : IServerPacketHandler
{
    private readonly ILogger<ServerPlayerLocationPacketHandler> logger;
    private readonly ServerState serverState;
    private readonly ServerPacketBroadcaster broadcaster;
    private readonly IOptionsMonitor<KickReasonOptions> kickReasons;

    public ServerPlayerLocationPacketHandler(
        ILogger<ServerPlayerLocationPacketHandler> logger,
        ServerState serverState,
        ServerPacketBroadcaster broadcaster,
        IOptionsMonitor<KickReasonOptions> kickReasons
    )
    {
        this.logger = logger;
        this.serverState = serverState;
        this.broadcaster = broadcaster;
        this.kickReasons = kickReasons;
    }

    public void Register(ServerPacketHandlerRegister register)
        => register.Register<PacketPlayerLocationChanged>(HandlePacket);

    private void HandlePacket(ServerPlayer player, PacketEnvelope envelope, PacketPlayerLocationChanged packet)
    {
        PlayerLocation oldLocation = player.Location;
        PlayerLocation newLocation = packet.Location;
        logger.LogDebug(
            AppEvents.GameState,
            "Player {p} is changing location from {p1} to {p2}.",
            player.Info,
            oldLocation,
            newLocation
        );

        if (!newLocation.IsInMap)
        {
            using (serverState.StateLock.AcquireWriteLock())
            {
                ServerChannel channel = player.Channel;
                ServerMap? oldMap = channel.GetMap(oldLocation.Map);
                ServerMap? debugMap = newLocation.IsInDebugMap
                    ? channel.GetMap(newLocation.Map)
                    : null;
                using (new ServerMapWriteLockScope(oldMap, debugMap))
                {
                    broadcaster.Queue(
                        new PacketPlayerLocationChangedNotification(newLocation, null),
                        channel.Players,
                        PacketEnvelope.FromSender(player.ID),
                        c => c.ID != player.ID
                    );

                    if (newLocation.IsInDebugMap)
                    {
                        // The snapshot marks map entry even when this observer creates the map.
                        var mapPlayers = debugMap?.GetPlayerMovedInitialDatas(player) ?? [];
                        player.Endpoint.TryQueuePacket(new PacketPlayerLocationChangedResponse(mapPlayers));
                    }

                    channel.OnPlayerMapMove(player, oldLocation.Map, newLocation.Map);
                    player.Location = newLocation;
                    player.State = null;
                }
            }

            return;
        }

        if (oldLocation.IsInMap && oldLocation.Map == newLocation.Map && packet.InitialState is null)
        {
            using (serverState.StateLock.AcquireWriteLock())
            {
                player.Location = newLocation;
                broadcaster.Queue(
                    new PacketPlayerLocationChangedNotification(newLocation, null),
                    player.Channel.Players,
                    PacketEnvelope.FromSender(player.ID),
                    c => c.ID != player.ID
                );
            }
            return;
        }

        if (packet.InitialState is null)
        {
            logger.LogWarning(
                AppEvents.GameState,
                "Player {p} didn't send its state when moving to {loc}.",
                player.Info,
                newLocation
            );
            player.Endpoint.Disconnect(DisconnectReason.InvalidPacketWithState);
            return;
        }
        if (!PlayerPacketValidator.HasValidFollowerCount(packet.InitialState))
        {
            logger.LogWarning(AppEvents.GameState, "Player {p} sent too many followers in its initial state.", player.Info);
            player.Endpoint.Disconnect(
                DisconnectReason.Kicked,
                kickReasons.CurrentValue.Get(player.LanguageCode).TooManyFollowers
            );
            return;
        }

        Debug.Assert(newLocation.IsInMap);
        using (serverState.StateLock.AcquireWriteLock())
        {
            ServerChannel channel = player.Channel;
            channel.Maps.TryGetValue(newLocation.Map, out ServerMap? mapTo);
            ServerMap? oldMap = channel.GetMap(oldLocation.Map);
            using (new ServerMapWriteLockScope(oldMap, mapTo))
            {
                PacketPlayerLocationChangedNotification generalPacket = new(newLocation, null);
                var mapPlayers = mapTo?.GetPlayerMovedInitialDatas(player) ?? [];
                PacketPlayerLocationChangedResponse responsePacket = new(mapPlayers);
                PacketEnvelope playerEnvelope = PacketEnvelope.FromSender(player.ID);

                broadcaster.Queue(
                    generalPacket,
                    channel.Players,
                    playerEnvelope,
                    c => c.ID != player.ID && (mapTo is null || !mapTo.Players.Contains(c))
                );
                if (mapTo is not null)
                {
                    PacketPlayerLocationChangedNotification withStatePacket = new(newLocation, packet.InitialState.Clone());
                    broadcaster.Queue(withStatePacket, mapTo.Players, playerEnvelope, c => c.ID != player.ID);
                }
                player.Endpoint.TryQueuePacket(responsePacket);

                channel.OnPlayerMapMove(player, oldLocation.Map, newLocation.Map);
                player.Location = newLocation;
                player.State = packet.InitialState;
            }
        }
    }
}
