using System.Collections.Frozen;

namespace MiaoNet.Shared;

public delegate void ClientPacketHandler<TState, TPacket>(TState state, PacketEnvelope envelope, TPacket packet)
    where TPacket : IContextualPacket;

public sealed class ClientPacketHandlerRegister<TState>
{
    public Dictionary<Type, ClientPacketHandler<TState, IContextualPacket>> Dictionary { get; set; } = new();

    public void Register<TPacket>(ClientPacketHandler<TState, TPacket> handler) where TPacket : IContextualPacket
    {
        void HandlePacket(TState state, PacketEnvelope envelope, IContextualPacket p) => handler(state, envelope, (TPacket)p);

        Dictionary.Add(typeof(TPacket), HandlePacket);
    }
}

public sealed class ClientPacketDispatcher<TState>
{
    private readonly FrozenDictionary<Type, ClientPacketHandler<TState, IContextualPacket>> dictionary;

    public ClientPacketDispatcher(ClientPacketHandlerRegister<TState> register)
    {
        dictionary = register.Dictionary.ToFrozenDictionary();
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
