using MiaoNet.Shared;
using Microsoft.Extensions.Options;

namespace MiaoNet.Server;

internal sealed class ServerPlayerRegistration
{
    private readonly ServerState state;
    private readonly IReadOnlyList<ServerChatChannel> chatChannels;
    private readonly IOptionsMonitor<AnnouncementsOptions> announcements;
    private readonly IOptionsMonitor<ChatChannelOptions> chatChannelOptions;
    private readonly ServerPacketBroadcaster broadcaster;

    public ServerPlayerRegistration(
        ServerState state,
        IReadOnlyList<ServerChatChannel> chatChannels,
        IOptionsMonitor<AnnouncementsOptions> announcements,
        IOptionsMonitor<ChatChannelOptions> chatChannelOptions,
        ServerPacketBroadcaster broadcaster
    )
    {
        this.state = state;
        this.chatChannels = chatChannels;
        this.announcements = announcements;
        this.chatChannelOptions = chatChannelOptions;
        this.broadcaster = broadcaster;
    }

    public void Register(
        ServerPlayer player,
        LanguageCode language,
        ServerConnectionLifecycle lifecycle
    )
    {
        using (state.StateLock.AcquireWriteLock())
        {
            PacketClientInitial initial = CreateInitialPacket(player, language);
            if (!player.Endpoint.TryQueuePacket(initial))
                throw new IOException($"Could not queue the initial snapshot for {player}.");

            state.AddPlayer(player);
            lifecycle.MarkRegistered();

            NotifyJoined(player);
        }
    }

    public void RemoveAndNotify(ServerPlayer player)
    {
        using (state.StateLock.AcquireWriteLock())
        {
            state.RemovePlayer(player);
            broadcaster.Queue(new PacketPlayerLeft(player.ID), state.Players.Values);
        }
    }

    private PacketClientInitial CreateInitialPacket(ServerPlayer player, LanguageCode language)
    {
        var channels = state.Channels
            .Where(c => !c.Value.IsPrivate || c.Value.ID == player.Channel.ID)
            .Select(c => new PacketClientInitial.Channel(c.Value.ID, c.Value.Info))
            .ToList();
        var playerInfos = state.Players.Values.Select(visiblePlayer =>
        {
            bool sameChannel = visiblePlayer.Channel.ID == player.Channel.ID;
            bool hidden = visiblePlayer.Channel.IsPrivate && !sameChannel;
            return new PacketClientInitial.Player(
                hidden ? ChannelInfo.PrivateChannelVirtualID : visiblePlayer.Channel.ID,
                visiblePlayer.ID,
                visiblePlayer.Info,
                sameChannel ? visiblePlayer.Location : PlayerLocation.Empty,
                sameChannel ? visiblePlayer.GlobalFlags : PlayerGlobalFlags.None
            );
        }).ToList();

        AnnouncementsStrings strings = announcements.CurrentValue[language];
        IReadOnlyDictionary<string, ChatChannelStrings> localizedChatChannels = chatChannelOptions.CurrentValue[language];
        List<ChatChannelInfo> chatInfos = chatChannels.Select(c => c.ToInfo(localizedChatChannels)).ToList();

        return new(
            player.Channel.ID,
            player.ID,
            player.Info,
            channels,
            chatInfos,
            playerInfos,
            new(strings.PlayerJoined, strings.PlayerLeft),
            strings.PlayerJoinMessage,
            state.TickRate
        );
    }

    private void NotifyJoined(ServerPlayer player)
    {
        PacketPlayerJoined joined = new(player.Channel.ID, player.ID, player.Info);
        if (!player.Channel.IsPrivate)
        {
            broadcaster.Queue(joined, state.Players.Values.Where(c => c.ID != player.ID));
            return;
        }

        broadcaster.Queue(
            joined,
            player.Channel.Players.Where(c => c.ID != player.ID)
        );
        broadcaster.Queue(
            new PacketPlayerJoined(ChannelInfo.PrivateChannelVirtualID, player.ID, player.Info),
            state.Players.Values.Where(c => c.ID != player.ID && !player.Channel.Players.Contains(c))
        );
    }
}
