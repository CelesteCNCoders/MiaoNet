using System.Collections.Frozen;
using MiaoNet.Shared;

namespace MiaoNet.Server;

public delegate void ServerPacketHandler<TPacket>(ServerPlayer player, PacketEnvelope envelope, TPacket packet)
    where TPacket : IContextualPacket;

public sealed class ServerPacketHandlerRegister
{
    public Dictionary<Type, ServerPacketHandler<IContextualPacket>> Dictionary { get; } = new();

    public void Register<TPacket>(ServerPacketHandler<TPacket> handler) where TPacket : IContextualPacket
    {
        void HandlePacket(ServerPlayer player, PacketEnvelope envelope, IContextualPacket packet)
            => handler(player, envelope, (TPacket)packet);

        Dictionary.Add(typeof(TPacket), HandlePacket);
    }
}

public sealed class ServerPacketDispatcher
{
    private readonly FrozenDictionary<Type, ServerPacketHandler<IContextualPacket>> dictionary;

    public ServerPacketDispatcher(ServerPacketHandlerRegister register)
    {
        dictionary = register.Dictionary.Select(pair => new KeyValuePair<Type, ServerPacketHandler<IContextualPacket>>(pair.Key, pair.Value)).ToFrozenDictionary();
    }

    public bool DispatchPacket(ServerPlayer player, PacketEnvelope envelope, IContextualPacket packet)
    {
        if (!dictionary.TryGetValue(packet.GetType(), out var handler))
            return false;

        handler(player, envelope, packet);
        return true;
    }
}
