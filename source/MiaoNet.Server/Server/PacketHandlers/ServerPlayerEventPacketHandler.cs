using MiaoNet.Shared;

namespace MiaoNet.Server;

internal sealed class ServerPlayerEventPacketHandler : IServerPacketHandler
{
    private readonly ServerState serverState;
    private readonly ServerPacketBroadcaster broadcaster;

    public ServerPlayerEventPacketHandler(
        ServerState serverState, ServerPacketBroadcaster broadcaster)
    {
        this.serverState = serverState;
        this.broadcaster = broadcaster;
    }

    public void Register(ServerPacketHandlerRegister register)
    {
        register.Register<PacketEmote>(HandlePacket);
        register.Register<PacketEmoteText>(HandlePacket);
        register.Register<PacketPlayerLiveState>(HandlePacket);
        register.Register<PacketPlayerPlayedAudio>(HandlePacket);
        register.Register<PacketCreateFireworks>(HandlePacket);
        register.Register<PacketPlayerDashTrail>(HandlePacket);
    }

    private void HandlePacket(ServerPlayer player, PacketEnvelope envelope, PacketEmote packet)
        => ForwardToSyncScope(player, packet);

    private void HandlePacket(ServerPlayer player, PacketEnvelope envelope, PacketEmoteText packet)
        => ForwardToSyncScope(player, packet);

    private void HandlePacket(ServerPlayer player, PacketEnvelope envelope, PacketPlayerLiveState packet)
        => ForwardToSyncScope(player, packet);

    private void HandlePacket(ServerPlayer player, PacketEnvelope envelope, PacketPlayerPlayedAudio packet)
        => ForwardToSyncScope(player, packet);

    private void HandlePacket(ServerPlayer player, PacketEnvelope envelope, PacketPlayerDashTrail packet)
        => ForwardToSyncScope(player, packet);

    private void HandlePacket(ServerPlayer player, PacketEnvelope envelope, PacketCreateFireworks packet)
    {
        if (player.TryConsumeFireworksToken())
            ForwardToSyncScope(player, packet);
        else
            player.Endpoint.Disconnect(DisconnectReason.Kicked, "Too many fireworks.");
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
