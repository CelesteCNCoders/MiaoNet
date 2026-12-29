using MiaoNet.Shared;
using Microsoft.Extensions.Logging;

namespace MiaoNet.Server;

internal sealed class ServerChannelMovePacketHandler : IServerPacketHandler
{
    private readonly ILogger<ServerChannelMovePacketHandler> logger;
    private readonly ServerState serverState;
    private readonly ServerPacketBroadcaster broadcaster;

    public ServerChannelMovePacketHandler(
        ILogger<ServerChannelMovePacketHandler> logger,
        ServerState serverState,
        ServerPacketBroadcaster broadcaster
    )
    {
        this.logger = logger;
        this.serverState = serverState;
        this.broadcaster = broadcaster;
    }

    public void Register(ServerPacketHandlerRegister register)
        => register.Register<PacketPlayerChannelMove>(HandlePacket);

    private void HandlePacket(ServerPlayer player, PacketEnvelope envelope, PacketPlayerChannelMove packet)
    {
        if (!NameValidator.IsValid(packet.TargetChannelName))
        {
            logger.LogWarning(AppEvents.Channel, "{player} sent an invalid channel name: {name}.", player.Info, packet.TargetChannelName);
            player.Endpoint.TryQueuePacket(new PacketPlayerChannelMoveFailed(
                PacketPlayerChannelMoveFailed.FailedReason.InvalidChannelName,
                packet.TargetChannelName
            ));
            return;
        }

        logger.LogInformation(
            AppEvents.Channel,
            "{player} is moving from channel \"{from}\" to \"{to}\".",
            player,
            player.Channel.Info.Name,
            packet.TargetChannelName
        );

        bool notifyChannelCreated = false;

        using (serverState.StateLock.AcquireWriteLock())
        {
            ServerChannel fromChannel = player.Channel;
            PlayerMapLocation mapLocation = player.Location.Map;
            ServerMap? fromMap = fromChannel.GetMap(mapLocation);
            if (!serverState.TryGetChannelByName(packet.TargetChannelName, out ServerChannel? targetChannel))
            {
                targetChannel = serverState.CreateNewChannel(new ChannelInfo(packet.TargetChannelName));
                serverState.AddChannel(targetChannel);

                if (targetChannel.IsPrivate)
                    notifyChannelCreated = true;
                else
                    broadcaster.Queue(new PacketChannelCreated(targetChannel.ID, targetChannel.Info), serverState.Players.Values);
            }
            else if (targetChannel.IsPrivate && !targetChannel.Players.Contains(player))
            {
                notifyChannelCreated = true;
            }

            targetChannel.Maps.TryGetValue(mapLocation, out ServerMap? mapTo);
            using (new ServerMapWriteLockScope(fromMap, mapTo))
            {
                List<PlayerPresenceDataWithID> channelPlayers = [];
                foreach (ServerPlayer targetPlayer in targetChannel.Players)
                {
                    if (targetPlayer.ID != player.ID)
                    {
                        channelPlayers.Add(new(
                            targetPlayer.ID,
                            new PlayerPresenceData(targetPlayer.Location, targetPlayer.GlobalFlags)
                        ));
                    }
                }
                var mapPlayers = mapTo?.GetPlayerMovedInitialDatas(player);

                if (notifyChannelCreated)
                    player.Endpoint.TryQueuePacket(new PacketChannelCreated(targetChannel.ID, targetChannel.Info));

                player.Endpoint.TryQueuePacket(
                    new PacketPlayerChannelMovedResponse(targetChannel.ID, mapPlayers, channelPlayers)
                );

                PacketEnvelope playerEnvelope = PacketEnvelope.FromSender(player.ID);
                if (mapTo is not null)
                {
                    PacketPlayerChannelMovedNotification sameMapNotification = new(
                        targetChannel.ID,
                        player.State is null ? null : new PlayerMovedInitialData(player.State.Clone()),
                        new PlayerPresenceData(player.Location, player.GlobalFlags)
                    );
                    broadcaster.Queue(sameMapNotification, mapTo.Players, playerEnvelope, c => c.ID != player.ID);
                }

                PacketPlayerChannelMovedNotification sameChannelNotification = new(
                    targetChannel.ID,
                    null,
                    new PlayerPresenceData(player.Location, player.GlobalFlags)
                );
                broadcaster.Queue(
                    sameChannelNotification,
                    targetChannel.Players,
                    playerEnvelope,
                    c => c.ID != player.ID && (mapTo is null || !mapTo.Players.Contains(c))
                );

                int visibleChannelID = targetChannel.IsPrivate ? ChannelInfo.PrivateChannelVirtualID : targetChannel.ID;
                broadcaster.Queue(
                    new PacketPlayerChannelMovedNotification(visibleChannelID),
                    serverState.Players.Values,
                    playerEnvelope,
                    c => c.ID != player.ID && c.Channel != targetChannel
                );

                serverState.PlayerChannelMoveCore(player, fromChannel, targetChannel);
            }
        }
    }
}
