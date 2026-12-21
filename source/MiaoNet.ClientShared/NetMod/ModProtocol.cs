using System.Globalization;
using MiaoNet.Shared;
using Registration = MiaoNet.ClientShared.ModNetwork.Registration;

namespace MiaoNet.ClientShared;

public sealed class ModProtocol
{
    private readonly Dictionary<ushort, IMessageDefinition> messages = new();
    private readonly Dictionary<Type, IMessageDefinition> messagesByType = new();
    private bool frozen;

    internal ModProtocolInfo Info { get; }
    internal Registration? Registration { get; set; }
    public string Name => Info.Name;
    public ushort Version => Info.Version;
    public ModSession? Session => Registration?.Session;

    public event Action<ModSession>? Connected;
    public event Action<ModSession>? Disconnected;
    public event Action<IModPlayer>? PlayerAvailable;
    public event Action<IModPlayer>? PlayerUnavailable;

    public ModProtocol(string name, ushort version)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!ModProtocolInfo.IsValidName(name))
            throw new ArgumentException(ClientSharedSR.InvalidModProtocolName, nameof(name));
        Info = new(name, version);
    }

    public void Define<T>(ushort id, Action<MessageContext, T> handler) where T : IRefBinarySerializable<T>
    {
        ArgumentNullException.ThrowIfNull(handler);
        if (frozen)
            throw new InvalidOperationException(ClientSharedSR.RegisteredModProtocolDefinitionsAreFrozen);
        if (messagesByType.ContainsKey(typeof(T)))
            throw new ArgumentException(string.Format(CultureInfo.InvariantCulture,
                ClientSharedSR.MessageTypeAlreadyDefined, typeof(T)), nameof(T));
        MessageDefinition<T> message = new(id, handler);
        messages.Add(id, message);
        messagesByType.Add(typeof(T), message);
    }

    internal MessageDefinition<T> GetMessage<T>() where T : IRefBinarySerializable<T>
    {
        if (!messagesByType.TryGetValue(typeof(T), out var message))
            throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                ClientSharedSR.MessageTypeNotDefinedOnProtocol, typeof(T), Name));
        return (MessageDefinition<T>)message;
    }

    internal void Attach(Registration registration)
    {
        frozen = true;
        Registration = registration;
    }

    internal void Dispatch(MessageContext context, ushort id, ref RefBinaryReader reader)
    {
        if (messages.TryGetValue(id, out var message))
            message.Dispatch(context, ref reader);
    }

    internal void OnConnected(ModSession session)
        => Invoke(session, Connected, session, () => session.IsConnected);

    internal void OnDisconnected(ModSession session, Func<bool> isCurrent)
        => Invoke(session, Disconnected, session, isCurrent);

    internal void OnPlayerAvailable(ModSession session, IModPlayer player)
        => Invoke(session, PlayerAvailable, player, () => session.IsConnected && session.IsCompatible(player.ID));

    internal void OnPlayerUnavailable(ModSession session, IModPlayer player)
        => Invoke(session, PlayerUnavailable, player, () => session.IsConnected && !session.IsCompatible(player.ID));

    private static void Invoke<T>(ModSession session, Action<T>? handlers, T value, Func<bool> isCurrent)
    {
        if (handlers is null)
            return;
        foreach (Action<T> handler in handlers.GetInvocationList())
        {
            if (!isCurrent())
                break;
            try
            {
                handler(value);
            }
            catch (Exception ex)
            {
                session.LogError(ex);
            }
        }
    }
}
