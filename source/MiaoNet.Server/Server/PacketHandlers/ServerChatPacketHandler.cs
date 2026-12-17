using MiaoNet.Shared;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MiaoNet.Server;

internal sealed class ServerChatPacketHandler : IServerPacketHandler
{
    private readonly ILogger<ServerChatPacketHandler> logger;
    private readonly ServerState serverState;
    private readonly IReadOnlyDictionary<int, ServerChatChannel> chatChannelsById;
    private readonly ServerPacketBroadcaster broadcaster;
    private readonly IOptionsMonitor<KickReasonOptions> kickReasons;

    public ServerChatPacketHandler(
        ILogger<ServerChatPacketHandler> logger,
        ServerState serverState,
        IReadOnlyList<ServerChatChannel> chatChannels,
        ServerPacketBroadcaster broadcaster,
        IOptionsMonitor<KickReasonOptions> kickReasons
    )
    {
        this.logger = logger;
        this.serverState = serverState;
        chatChannelsById = chatChannels.ToDictionary(channel => channel.ID);
        this.broadcaster = broadcaster;
        this.kickReasons = kickReasons;
    }

    public void Register(ServerPacketHandlerRegister register)
    {
        register.Register<PacketSendChatMessage>(HandlePacket);
        register.Register<PacketSendPrivateChatMessage>(HandlePacket);
    }

    private void HandlePacket(ServerPlayer player, PacketEnvelope envelope, PacketSendChatMessage packet)
    {
        if (IsChatMessageTooLong(player, packet.Content))
        {
            return;
        }
        if (!chatChannelsById.TryGetValue(packet.ChatChannelID, out var chatChannel) || !chatChannel.CanSend)
        {
            logger.LogWarning(
                AppEvents.GameChat,
                "{player} attempted to send chat to unavailable or read-only channel {channelId}.",
                player.Info,
                packet.ChatChannelID
            );
            return;
        }

        logger.LogInformation(AppEvents.GameChat, "[{channel}] {player}: {msg}", chatChannel.Key, player.Info, packet.Content);
        PacketChatMessage chatMessage = new(
            DateTime.UtcNow,
            ChatMessageType.Channel,
            chatChannel.ID,
            player.ID,
            packet.Content
        );
        switch (chatChannel.Scope)
        {
            case ChatChannelScope.Global:
                broadcaster.Queue(chatMessage, serverState.Players.Values);
                break;
            case ChatChannelScope.PlayerChannel:
                using (serverState.StateLock.AcquireReadLock())
                    broadcaster.Queue(chatMessage, player.Channel.Players);
                break;
            case ChatChannelScope.PlayerMap:
                using (serverState.StateLock.AcquireReadLock())
                    broadcaster.Queue(
                        chatMessage,
                        player.Channel.Players,
                        predicate: c => c.Location.Map == player.Location.Map
                    );
                break;
        }
    }

    private void HandlePacket(
        ServerPlayer player,
        PacketEnvelope envelope,
        PacketSendPrivateChatMessage request
    )
    {
        if (IsChatMessageTooLong(player, request.Content))
            return;

        if (serverState.Players.TryGetValue(request.TargetPlayerID, out var target))
        {
            logger.LogInformation(
                AppEvents.GameChat,
                "{player} -> {target}: {msg}",
                player.Info,
                target.Info,
                request.Content
            );

            target.Endpoint.TryQueuePacket(
                new PacketChatMessage(DateTime.UtcNow, ChatMessageType.PrivateMessage, null, player.ID, request.Content)
            );
            player.Endpoint.TryRespond(envelope, new PacketSendPrivateChatMessageResponse(DateTime.UtcNow, PacketSendPrivateChatMessageResponse.SendResult.Success));
        }
        else
        {
            logger.LogInformation(
                AppEvents.GameChat,
                "{player} tried to send a private message to player (id {id}), which does not exist.",
                player.Info,
                request.TargetPlayerID
            );
            player.Endpoint.TryRespond(
                envelope,
                new PacketSendPrivateChatMessageResponse(DateTime.UtcNow, PacketSendPrivateChatMessageResponse.SendResult.NoSuchPlayer)
            );
        }
    }

    private bool IsChatMessageTooLong(ServerPlayer player, string content)
    {
        if (content.Length <= PlayerLimits.MaxChatMessageLength)
            return false;

        logger.LogWarning(AppEvents.GameChat, "{player} sent an oversized chat message.", player.Info);
        player.Endpoint.Disconnect(
            DisconnectReason.Kicked,
            kickReasons.CurrentValue.Get(player.LanguageCode).ChatTooLong
        );
        return true;
    }
}
