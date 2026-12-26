using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

internal sealed class ClientRequestPacketHandler
{
    private readonly MiaoNetContext context;

    public ClientRequestPacketHandler(MiaoNetContext context)
    {
        this.context = context;
    }
    public void HandlePacket(ClientState state, PacketEnvelope envelope, PacketBeTeleportedRequest request)
    {
        if (Engine.Scene is not Level level)
        {
            context.Response(envelope, new PacketBeTeleportedResponse(null));
            return;
        }

        Player? player = level.Tracker.GetEntity<Player>();
        Vector2 position;
        if (player is not null)
        {
            position = player.Position;
        }
        else
        {
            PlayerDeadBody? body = level.Entities.FindFirst<PlayerDeadBody>();
            if (body is null)
            {
                context.Response(envelope, new PacketBeTeleportedResponse(null));
                return;
            }

            position = body.Position;
        }

        context.Response(envelope, new PacketBeTeleportedResponse(
            PlayerSessionData.CreateFrom(level.Session, position)
        ));
    }
}
