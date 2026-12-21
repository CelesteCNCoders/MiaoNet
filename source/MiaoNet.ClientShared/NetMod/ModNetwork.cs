using MiaoNet.Shared;

namespace MiaoNet.ClientShared;

public sealed class ModNetwork
{
    private readonly Action protocolsChanged;
    private readonly Action<Exception> logError;
    private readonly Action<string> logDebug;
    private readonly Dictionary<ModProtocolInfo, Registration> registrations = new();
    private ModProtocolSnapshot? snapshot;
    private Dictionary<int, ModSession>? sessions;
    private int generation;

    internal ModNetwork(Action protocolsChanged, Action<Exception> logError, Action<string> logDebug)
    {
        this.protocolsChanged = protocolsChanged;
        this.logError = logError;
        this.logDebug = logDebug;
    }

    public IDisposable Register(ModProtocol protocol)
    {
        ArgumentNullException.ThrowIfNull(protocol);
        if (protocol.Registration is not null || registrations.ContainsKey(protocol.Info))
            throw new InvalidOperationException(ClientSharedSR.ModProtocolAlreadyRegistered);
        if (registrations.Count == ModProtocolInfo.MaxCount)
            throw new InvalidOperationException(ClientSharedSR.TooManyModProtocols);

        Registration registration = new(this, protocol);
        registrations.Add(protocol.Info, registration);
        protocol.Attach(registration);
        logDebug($"Registered NetMod protocol {protocol.Name} v{protocol.Version}.");
        snapshot = null;
        protocolsChanged();
        return registration;
    }

    internal sealed class Registration : IDisposable
    {
        private readonly ModNetwork network;
        internal ModProtocol Protocol { get; }
        internal ModSession? Session { get; set; }

        internal Registration(ModNetwork network, ModProtocol protocol)
        {
            this.network = network;
            Protocol = protocol;
        }

        public void Dispose()
        {
            if (Protocol.Registration != this)
                return;

            Protocol.Registration = null;
            Session?.Disconnect();
            network.registrations.Remove(Protocol.Info);
            network.logDebug($"Unregistered NetMod protocol {Protocol.Name} v{Protocol.Version}.");
            network.snapshot = null;
            network.protocolsChanged();
        }
    }

    internal ModProtocolSnapshot CreateSnapshot() => snapshot ??= new(registrations.Keys);

    internal void Connect(ModProtocolSnapshot snapshot, PacketClientInitial initial, IModPlayerDirectory directory,
        Func<PacketModSend, bool> send)
    {
        if (snapshot != this.snapshot)
            return;

        Dictionary<int, ModSession> current = new();
        for (int i = 0; i < initial.ProtocolIDs.Length; i++)
        {
            int id = initial.ProtocolIDs[i];
            Registration registration = registrations[snapshot.Protocols[i]];
            current.Add(id, new(registration, id, directory, send, logError, logDebug));
        }

        foreach (var player in initial.Players)
        {
            foreach (int id in player.ProtocolIDs)
            {
                if (current.TryGetValue(id, out var session))
                    session.Peers.Add(player.PlayerID, directory.FindPlayer(player.PlayerID)!);
            }
        }

        generation++;
        sessions = current;
        if (current.Count > 0)
            logDebug($"Connected NetMod protocols: {string.Join(", ", current.Values.Select(s => $"{s.Registration.Protocol.Name} v{s.Registration.Protocol.Version} (id {s.ProtocolID})"))}.");
        foreach (ModSession session in current.Values)
            session.Registration.Session = session;
        foreach (ModSession session in current.Values)
            session.Registration.Protocol.OnConnected(session);
        foreach (ModSession session in current.Values)
        {
            foreach (IModPlayer player in session.Peers.Values)
            {
                if (!session.IsConnected)
                    return;
                NotifyAvailable(session, player);
            }
        }
    }

    internal void Disconnect()
    {
        var previous = sessions;
        if (previous is null)
            return;

        sessions = null;
        if (previous.Count > 0)
            logDebug("Disconnected NetMod protocols.");
        int disconnectedGeneration = generation;
        foreach (ModSession session in previous.Values)
            session.Disconnect();
        foreach (ModSession session in previous.Values)
        {
            Registration registration = session.Registration;
            registration.Protocol.OnDisconnected(session, () => generation == disconnectedGeneration
                && registration.Protocol.Registration == registration);
        }
    }

    internal void PlayerJoined(IModPlayer player, int[] protocolIDs)
    {
        var current = sessions;
        if (current is null)
            return;

        List<ModSession> changed = new();
        foreach (int id in protocolIDs)
        {
            if (current.TryGetValue(id, out var session) && session.Peers.TryAdd(player.ID, player))
                changed.Add(session);
        }
        foreach (ModSession session in changed)
            NotifyAvailable(session, player);
    }

    private void NotifyAvailable(ModSession session, IModPlayer player)
    {
        ModProtocol protocol = session.Registration.Protocol;
        logDebug($"NetMod protocol {protocol.Name}: {player.Info.Name} (id: {player.ID}) became available.");
        protocol.OnPlayerAvailable(session, player);
    }

    internal void PlayerLeft(IModPlayer player)
    {
        if (sessions is null)
            return;

        List<ModSession> changed = new();
        foreach (ModSession session in sessions.Values)
        {
            if (session.Peers.Remove(player.ID))
                changed.Add(session);
        }
        foreach (ModSession session in changed)
        {
            logDebug($"NetMod protocol {session.Registration.Protocol.Name}: {player.Info.Name} (id: {player.ID}) became unavailable.");
            session.Registration.Protocol.OnPlayerUnavailable(session, player);
        }
    }

    internal void Receive(int senderID, PacketModDelivery packet)
    {
        if (sessions is null || !sessions.TryGetValue(packet.ProtocolID, out var session)
            || !session.IsConnected || !session.Peers.TryGetValue(senderID, out var sender))
            return;

        try
        {
            RefBinaryReader reader = new(packet.Payload);
            ushort id = checked((ushort)reader.Read7BitEncodedInt());
            logDebug($"Received NetMod message {id} from {sender.Info.Name} (id: {senderID}) on protocol {session.Registration.Protocol.Name}.");
            session.Registration.Protocol.Dispatch(new(session, sender), id, ref reader);
        }
        catch (Exception ex)
        {
            logError(ex);
        }
    }
}
