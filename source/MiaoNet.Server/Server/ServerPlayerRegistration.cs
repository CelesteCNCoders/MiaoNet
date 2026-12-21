using MiaoNet.Shared;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MiaoNet.Server;

internal sealed class ServerPlayerRegistration
{
    private readonly ServerState state;
    private readonly IReadOnlyList<ServerChatChannel> chatChannels;
    private readonly IOptionsMonitor<AnnouncementsOptions> announcements;
    private readonly IOptionsMonitor<ChatChannelOptions> chatChannelOptions;
    private readonly ServerPacketBroadcaster broadcaster;
    private readonly ILogger<ServerPlayerRegistration> logger;

    public ServerPlayerRegistration(
        ServerState state,
        IReadOnlyList<ServerChatChannel> chatChannels,
        IOptionsMonitor<AnnouncementsOptions> announcements,
        IOptionsMonitor<ChatChannelOptions> chatChannelOptions,
        ServerPacketBroadcaster broadcaster,
        ILogger<ServerPlayerRegistration> logger
    )
    {
        this.state = state;
        this.chatChannels = chatChannels;
        this.announcements = announcements;
        this.chatChannelOptions = chatChannelOptions;
        this.broadcaster = broadcaster;
        this.logger = logger;
    }

    public void Register(
        ServerPlayer player,
        LanguageCode language,
        ServerConnectionLifecycle lifecycle,
        params IReadOnlyList<ModProtocolInfo> netMods
    )
    {
        using (state.StateLock.AcquireWriteLock())
        {
            player.ProtocolIDs = state.RegisterModProtocols(netMods);
            if (netMods.Count > 0)
            {
                string protocols = string.Join(", ", netMods.Select((protocol, index) =>
                    $"{protocol.Name} v{protocol.Version} (id {player.ProtocolIDs[index]})"));
                logger.LogInformation(AppEvents.NetMod, "{player} registered NetMod protocols: {protocols}.", player, protocols);
            }
            PacketClientInitial initial = CreateInitialPacket(player, language);
            if (!player.Endpoint.TryQueuePacket(initial))
                throw new IOException($"Could not queue the initial snapshot for {player}.");

            state.AddPlayer(player);
            lifecycle.MarkRegistered();

            NotifyJoined(player, initial.Players);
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
                sameChannel ? visiblePlayer.GlobalFlags : PlayerGlobalFlags.None,
                SharedProtocols(player, visiblePlayer)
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
            player.ProtocolIDs
        );
    }

    private static int[] SharedProtocols(ServerPlayer player, ServerPlayer other)
    {
        if (player.ProtocolIDs.Length == 0 || other.ProtocolIDs.Length == 0)
            return [];
        return player.ProtocolIDs.Where(id => other.ProtocolIDs.Contains(id)).ToArray();
    }

    private void NotifyJoined(ServerPlayer player, IReadOnlyCollection<PacketClientInitial.Player> peers)
    {
        foreach (var peer in peers)
        {
            ServerPlayer recipient = state.Players[peer.PlayerID];
            bool hidden = player.Channel.IsPrivate && recipient.Channel != player.Channel;
            int channelID = hidden ? ChannelInfo.PrivateChannelVirtualID : player.Channel.ID;
            recipient.Endpoint.TryQueuePacket(new PacketPlayerJoined(channelID, player.ID, player.Info, peer.ProtocolIDs));
        }
    }
}
