using System.Diagnostics.CodeAnalysis;
using MiaoNet.Shared;

namespace MiaoNet.ClientShared;

public sealed class ModSession
{
    private IModPlayerDirectory? directory;
    private Func<PacketModSend, bool>? enqueue;

    internal ModNetwork.Registration Registration { get; }
    internal int ProtocolID { get; }
    internal Dictionary<int, IModPlayer> Peers { get; } = new();
    internal Action<Exception> LogError { get; }
    internal Action<string> LogDebug { get; }

    public bool IsConnected => Registration.Session == this;
    private IModPlayerDirectory Directory => directory ?? throw new ObjectDisposedException(nameof(ModSession));

    public IModPlayer Self => Directory.Self;
    public IReadOnlyCollection<IModPlayer> Players => Directory.Players;
    public IReadOnlyCollection<IModPlayer> CompatiblePlayers
    {
        get
        {
            ObjectDisposedException.ThrowIf(!IsConnected, this);
            return Peers.Values;
        }
    }

    internal ModSession(ModNetwork.Registration registration, int protocolID, IModPlayerDirectory directory,
        Func<PacketModSend, bool> enqueue, Action<Exception> logError, Action<string> logDebug)
    {
        Registration = registration;
        ProtocolID = protocolID;
        this.directory = directory;
        this.enqueue = enqueue;
        LogError = logError;
        LogDebug = logDebug;
    }

    internal void Disconnect()
    {
        Registration.Session = null;
        enqueue = null;
        directory = null;
        Peers.Clear();
    }

    public bool IsCompatible(int playerID) => playerID == Self.ID || Peers.ContainsKey(playerID);

    public bool TryGetPlayer(int playerID, [NotNullWhen(true)] out IModPlayer? player)
    {
        player = Directory.FindPlayer(playerID);
        return player is not null;
    }

    public bool Send<T>(Audience audience, T message) where T : IRefBinarySerializable<T>
        => SendCore(audience, message, echo: false);

    public bool Publish<T>(Audience audience, T message) where T : IRefBinarySerializable<T>
        => SendCore(audience, message, echo: true);

    private bool SendCore<T>(Audience audience, T message, bool echo) where T : IRefBinarySerializable<T>
    {
        ObjectDisposedException.ThrowIf(!IsConnected, this);
        var definition = Registration.Protocol.GetMessage<T>();
        ByteArrayBufferWriter buffer = new();
        RefBinaryWriter writer = new(buffer);
        writer.Write7BitEncodedInt(definition.ID);
        message.Serialize(ref writer);
        writer.Flush();
        if (buffer.WrittenCount > PacketModSend.MaxPayloadSize)
            throw new PacketTooLargeException(typeof(T), buffer.WrittenCount, PacketModSend.MaxPayloadSize);

        // A mod may disconnect or reconnect from its serializer
        // but who the heck will do that
        ObjectDisposedException.ThrowIf(enqueue is null, this);
        if (!enqueue(new(ProtocolID, audience, buffer.WrittenSpan.ToArray())))
            return false;

        LogDebug($"Sent NetMod message {definition.ID} on protocol {Registration.Protocol.Name} to {audience.Scope}.");
        if (echo)
            definition.Invoke(new(this, Self), message);
        return true;
    }
}
