using MiaoNet.Shared;
using Microsoft.Extensions.Options;

namespace MiaoNet.Server;

internal sealed class ServerPlayerEventPacketHandler : IServerPacketHandler
{
    private readonly ServerState serverState;
    private readonly ServerPacketBroadcaster broadcaster;
    private readonly IOptionsMonitor<KickReasonOptions> kickReasons;

    public ServerPlayerEventPacketHandler(
        ServerState serverState,
        ServerPacketBroadcaster broadcaster,
        IOptionsMonitor<KickReasonOptions> kickReasons
    )
    {
        this.serverState = serverState;
        this.broadcaster = broadcaster;
        this.kickReasons = kickReasons;
    }

    public void Register(ServerPacketHandlerRegister register)
    {
        register.Register<PacketEmote>(HandlePacket);
        register.Register<PacketEmoteText>(HandlePacket);
        register.Register<PacketPlayerLiveState>(HandlePacket);
        register.Register<PacketPlayerPlayedAudio>(HandlePacket);
        register.Register<PacketCreateFireworks>(HandlePacket);
    }

    private void HandlePacket(ServerPlayer player, PacketEnvelope envelope, PacketEmote packet)
        => ForwardToSyncScope(player, packet);

    private void HandlePacket(ServerPlayer player, PacketEnvelope envelope, PacketEmoteText packet)
        => ForwardToSyncScope(player, packet);

    private void HandlePacket(ServerPlayer player, PacketEnvelope envelope, PacketPlayerLiveState packet)
        => ForwardToSyncScope(player, packet);

    private void HandlePacket(ServerPlayer player, PacketEnvelope envelope, PacketPlayerPlayedAudio packet)
        => ForwardToSyncScope(player, packet);

    private void HandlePacket(ServerPlayer player, PacketEnvelope envelope, PacketCreateFireworks packet)
    {
        if (player.TryConsumeFireworksToken())
            ForwardToSyncScope(player, packet);
        else
            player.Endpoint.Disconnect(
                DisconnectReason.Kicked,
                kickReasons.CurrentValue.Get(player.LanguageCode).TooManyFireworks
            );
    }

    private void ForwardToSyncScope(ServerPlayer player, IContextualPacket packet)
    {
        using var scopeLock = serverState.StateLock.AcquireReadLock();
        broadcaster.Queue(
            packet,
            serverState.Players.Values,
            PacketEnvelope.FromSender(player.ID),
            c => c.ID != player.ID && c.ShouldSyncFrom(player)
        );
    }
}
