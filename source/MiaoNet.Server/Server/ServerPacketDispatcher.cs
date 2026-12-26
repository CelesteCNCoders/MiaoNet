using System.Collections.Frozen;
using MiaoNet.Shared;

namespace MiaoNet.Server;

public delegate void ServerPacketHandler<TPacket>(ServerPlayer player, PacketEnvelope envelope, TPacket packet)
    where TPacket : IContextualPacket;

public sealed class ServerPacketHandlerRegister
{
    private readonly Dictionary<Type, ServerPacketHandler<IContextualPacket>> dictionary = new();

    public void Register<TPacket>(ServerPacketHandler<TPacket> handler) where TPacket : IContextualPacket
    {
        void HandlePacket(ServerPlayer player, PacketEnvelope envelope, IContextualPacket packet)
            => handler(player, envelope, (TPacket)packet);

        dictionary.Add(typeof(TPacket), HandlePacket);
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

    public bool DispatchPacket(ServerPlayer player, PacketEnvelope envelope, IContextualPacket packet)
    {
        if (!dictionary.TryGetValue(packet.GetType(), out var handler))
            return false;

        handler(player, envelope, packet);
        return true;
    }
}
