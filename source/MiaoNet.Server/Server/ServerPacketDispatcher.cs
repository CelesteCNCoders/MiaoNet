using System.Collections.Frozen;
using MiaoNet.Shared;

namespace MiaoNet.Server;

public delegate Task ServerPacketHandler<TPacket>(MiaoClientConnection connection, PacketEnvelope envelope, TPacket packet)
    where TPacket : IContextualPacket;

public sealed class ServerPacketHandlerRegister
{
    private readonly Dictionary<Type, ServerPacketHandler<IContextualPacket>> dictionary = new();

    public void Register<TPacket>(ServerPacketHandler<TPacket> handler) where TPacket : IContextualPacket
    {
        Task HandlePacketAsync(MiaoClientConnection c, PacketEnvelope envelope, IContextualPacket p)
            => handler(c, envelope, (TPacket)p);

        dictionary.Add(typeof(TPacket), HandlePacketAsync);
    }

    public FrozenDictionary<Type, ServerPacketHandler<IContextualPacket>> ToFrozenDictionary()
        => dictionary.ToFrozenDictionary();
}

public sealed class ServerPacketDispatcher
{
    private readonly FrozenDictionary<Type, ServerPacketHandler<IContextualPacket>> dictionary;

    public ServerPacketDispatcher(ServerPacketHandlerRegister register)
    {
        dictionary = register.ToFrozenDictionary();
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
