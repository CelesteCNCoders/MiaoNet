using MiaoNet.Shared;
using Microsoft.Extensions.Logging;

namespace MiaoNet.Server;

internal interface IServerPacketHandler
{
    void Register(ServerPacketHandlerRegister register);
}

internal sealed class ServerPacketProcessor
{
    private readonly ILogger<ServerPacketProcessor> logger;
    private readonly ServerPacketDispatcher dispatcher;

    public ServerPacketProcessor(ILogger<ServerPacketProcessor> logger, IEnumerable<IServerPacketHandler> handlers)
    {
        this.logger = logger;
        ServerPacketHandlerRegister register = new();
        foreach (var handler in handlers)
            handler.Register(register);
        dispatcher = new(register);
    }

    public void HandlePacket(ServerPlayer player, PacketEnvelope envelope, IContextualPacket packet)
    {
        if (!dispatcher.DispatchPacket(player, envelope, packet))
            logger.LogWarning(AppEvents.Connection, "Received unhandled packet from {player}: {pc}.", player, packet.GetType());
    }
}
