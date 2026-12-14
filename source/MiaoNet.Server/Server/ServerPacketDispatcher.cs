using System.Collections.Frozen;
using MiaoNet.Shared;

namespace MiaoNet.Server;

public delegate Task ServerPacketHandler<TPacket>(MiaoClientConnection connection, PacketEnvelope envelope, TPacket packet)
    where TPacket : IContextualPacket;

public sealed class ServerPacketHandlerRegister
{
    public Dictionary<Type, ServerPacketHandler<IContextualPacket>> Dictionary { get; set; } = new();

    public void Register<TPacket>(ServerPacketHandler<TPacket> handler) where TPacket : IContextualPacket
    {
        Task HandlePacketAsync(MiaoClientConnection c, PacketEnvelope envelope, IContextualPacket p)
            => handler(c, envelope, (TPacket)p);

        Dictionary.Add(typeof(TPacket), HandlePacketAsync);
    }
}

public sealed class ServerPacketDispatcher
{
    private readonly FrozenDictionary<Type, ServerPacketHandler<IContextualPacket>> dictionary;

    public ServerPacketDispatcher(ServerPacketHandlerRegister register)
    {
        dictionary = register.Dictionary.Select(pair => new KeyValuePair<Type, ServerPacketHandler<IContextualPacket>>(pair.Key, pair.Value)).ToFrozenDictionary();
    }

    public async ValueTask<bool> DispatchPacketAsync(MiaoClientConnection connection, PacketEnvelope envelope, IContextualPacket packet)
    {
        if (dictionary.TryGetValue(packet.GetType(), out var handler))
        {
            await handler(connection, envelope, packet);
            return true;
        }
        else
        {
            return false;
        }
    }
}
