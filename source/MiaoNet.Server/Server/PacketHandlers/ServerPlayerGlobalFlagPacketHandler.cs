using MiaoNet.Shared;

namespace MiaoNet.Server;

internal sealed class ServerPlayerGlobalFlagPacketHandler : IServerPacketHandler
{
    private readonly ServerPacketBroadcaster broadcaster;
    private readonly ServerState serverState;

    public ServerPlayerGlobalFlagPacketHandler(ServerPacketBroadcaster broadcaster, ServerState serverState)
    {
        this.broadcaster = broadcaster;
        this.serverState = serverState;
    }

    public void Register(ServerPacketHandlerRegister register)
        => register.Register<PacketUpdateGlobalFlag>(HandlePacket);

    private void HandlePacket(ServerPlayer player, PacketEnvelope envelope, PacketUpdateGlobalFlag packet)
    {
        using (serverState.StateLock.AcquireWriteLock())
        {
            player.GlobalFlags = packet.Flags;
            broadcaster.Queue(
                packet,
                player.Channel.Players,
                PacketEnvelope.FromSender(player.ID),
                c => c.ID != player.ID
            );
        }
    }
}
