using MiaoNet.Shared;

namespace MiaoNet.Server;

internal sealed class ServerFrameDistributor
{
    private readonly ServerPacketBroadcaster broadcaster;

    public ServerFrameDistributor(ServerPacketBroadcaster broadcaster)
    {
        this.broadcaster = broadcaster;
    }

    public void QueueFrame(ServerPlayer source, ServerMap map, PacketPlayerFrame packet)
    {
        broadcaster.Queue(
            packet,
            map.Players,
            PacketEnvelope.FromSender(source.ID),
            player => player.ID != source.ID
        );
    }
}
