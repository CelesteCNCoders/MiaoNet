using MiaoNet.Shared;

namespace MiaoNet.Server;

internal sealed class ServerPacketBroadcaster
{
    public void Queue(
        IContextualPacket packet,
        IEnumerable<ServerPlayer> players,
        PacketEnvelope envelope = default,
        Predicate<ServerPlayer>? predicate = null
    )
    {
        foreach (var player in players)
        {
            if (predicate is null || predicate(player))
                player.Endpoint.TryQueuePacket(envelope, packet);
        }
    }
}
