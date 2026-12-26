using System.Collections.Frozen;

using MiaoNet.Shared;

namespace MiaoNet.ClientShared;

public delegate void ClientPacketHandler<TState, TPacket>(TState state, PacketEnvelope envelope, TPacket packet)
    where TPacket : IContextualPacket;

public sealed class ClientPacketHandlerRegister<TState>
{
    private readonly Dictionary<Type, ClientPacketHandler<TState, IContextualPacket>> dictionary = new();

    public void Register<TPacket>(ClientPacketHandler<TState, TPacket> handler) where TPacket : IContextualPacket
    {
        void HandlePacket(TState state, PacketEnvelope envelope, IContextualPacket p) => handler(state, envelope, (TPacket)p);

        dictionary.Add(typeof(TPacket), HandlePacket);
    }

    public FrozenDictionary<Type, ClientPacketHandler<TState, IContextualPacket>> ToFrozenDictionary()
        => dictionary.ToFrozenDictionary();
}

public sealed class ClientPacketDispatcher<TState>
{
    private readonly FrozenDictionary<Type, ClientPacketHandler<TState, IContextualPacket>> dictionary;

    public ClientPacketDispatcher(ClientPacketHandlerRegister<TState> register)
    {
        dictionary = register.ToFrozenDictionary();
    }

    public bool DispatchPacket(TState state, PacketEnvelope envelope, IContextualPacket packet)
    {
        if (dictionary.TryGetValue(packet.GetType(), out ClientPacketHandler<TState, IContextualPacket>? d))
        {
            d(state, envelope, packet);
            return true;
        }
        else
        {
            return false;
        }
    }
}
