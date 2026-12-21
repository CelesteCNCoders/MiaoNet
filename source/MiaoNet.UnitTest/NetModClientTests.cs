using Celeste.Mod.MiaoNet;
using MiaoNet.ClientShared;
using MiaoNet.Shared;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class NetModClientTests
{
    private readonly List<Exception> errors = new();
    private readonly ModNetwork network;
    private int changes;

    public NetModClientTests()
    {
        network = new(OnChanged, errors.Add, _ => { });
    }

    private void OnChanged()
    {
        changes++;
        network.Disconnect();
    }

    private static PacketClientInitial Initial(int[] ids, params int[] peerIDs)
        => new(1, 1, new(1, "self", "", "", Color.White), [new(1, new("main"))], [],
            [new(1, 2, new(2, "peer", "", "", Color.White), PlayerLocation.Empty, default, peerIDs)],
            new("", ""), "", ids);

    private ClientState Connect(PacketClientInitial initial, Func<PacketModSend, bool> send)
    {
        ClientState state = new(initial, false);
        network.Connect(network.CreateSnapshot(), initial, state, send);
        return state;
    }

    [TestMethod]
    public void RegisterFreezesDefinitionsAndChangesOnlyDistinctProtocolPairs()
    {
        ModProtocol protocol = new("Demo", 1);
        protocol.Define<Value>(1, (_, _) => { });
        Assert.ThrowsExactly<ArgumentException>(() => protocol.Define<Value>(2, (_, _) => { }));
        Assert.ThrowsExactly<ArgumentException>(() => protocol.Define<ChannelInfo>(1, (_, _) => { }));
        protocol.Define<ChannelInfo>(2, (_, _) => { });
        var first = network.Register(protocol);
        var stale = network.CreateSnapshot();
        Assert.ThrowsExactly<InvalidOperationException>(() => protocol.Define<Value>(2, (_, _) => { }));
        Assert.ThrowsExactly<InvalidOperationException>(() => network.Register(new("Demo", 1)));
        using var second = network.Register(new("Demo", 2));
        Assert.AreEqual(2, changes);
        CollectionAssert.AreEqual(new ModProtocolInfo[] { new("Demo", 1), new("Demo", 2) }, network.CreateSnapshot().Protocols.ToArray());
        var initial = Initial([5]);
        network.Connect(stale, initial, new ClientState(initial, false), _ => true);
        Assert.IsNull(protocol.Session);
        first.Dispose();
        first.Dispose();
        Assert.AreEqual(3, changes);
        Assert.AreEqual(new ModProtocolInfo("Demo", 2), network.CreateSnapshot().Protocols.Single());
    }

    [TestMethod]
    public void EventsAndMessagesFollowTheNegotiatedConnection()
    {
        ModProtocol protocol = new("Demo", 1);
        List<string> events = new();
        List<PacketModSend> packets = new();
        protocol.Define<Value>(ushort.MaxValue, (ctx, value) => events.Add($"{ctx.Sender.ID}:{value.Data}"));
        protocol.Connected += _ => events.Add("connected");
        protocol.PlayerAvailable += player => events.Add($"+{player.ID}");
        protocol.PlayerUnavailable += player => events.Add($"-{player.ID}");
        protocol.Disconnected += _ => events.Add("disconnected");
        using var registration = network.Register(protocol);
        Assert.IsNull(protocol.Session);
        var state = Connect(Initial([42], 33, 42), packet => { packets.Add(packet); return true; });
        var session = protocol.Session!;
        Assert.IsTrue(session.Send(Audience.Channel, new Value(7)));
        var sent = packets.Single();
        Assert.AreEqual(42, sent.ProtocolID);
        Assert.AreEqual(AudienceScope.Channel, sent.Audience.Scope);
        CollectionAssert.AreEqual(new byte[] { 255, 255, 3, 7 }, sent.Payload);
        network.PlayerJoined(state.OnNewPlayerJoined(1, 3, new(3, "other", "", "", Color.White), default), [33]);
        Assert.IsFalse(session.IsCompatible(3));
        Assert.IsTrue(session.TryGetPlayer(3, out var other));
        Assert.AreEqual("other", other.Info.Name);
        Assert.HasCount(2, session.Players);
        network.Receive(3, new(42, sent.Payload));
        network.Receive(2, new(42, sent.Payload));
        var leaving = state.GetPlayer(2);
        state.OnPlayerLeft(2);
        network.PlayerLeft(leaving);
        Assert.IsFalse(session.TryGetPlayer(2, out _));
        Assert.IsEmpty(session.CompatiblePlayers);
        network.Receive(2, new(42, sent.Payload));
        network.PlayerJoined(state.OnNewPlayerJoined(1, 4, new(4, "late", "", "", Color.White), default), [42]);
        network.Disconnect();
        network.Disconnect();
        Assert.IsNull(protocol.Session);
        Assert.IsFalse(session.IsConnected);
        Assert.ThrowsExactly<ObjectDisposedException>(() => session.Send(default, new Value(8)));
        Connect(Initial([9], 42), packet => { packets.Add(packet); return false; });
        Assert.ThrowsExactly<ObjectDisposedException>(() => session.Publish(default, new Value(8)));
        Assert.IsFalse(protocol.Session!.Publish(default, new Value(9)));
        Assert.HasCount(2, packets);
        Assert.AreEqual(9, packets.Last().ProtocolID);
        CollectionAssert.AreEqual(new[] { "connected", "+2", "2:7", "-2", "+4", "disconnected", "connected" }, events);
        Assert.IsEmpty(errors);
    }

    [TestMethod]
    public void ConnectedSeesInitialPlayersAndPublishEchoesOnlyAfterQueueing()
    {
        ModProtocol protocol = new("Demo", 1);
        List<string> events = new();
        protocol.Connected += session => events.Add(session.CompatiblePlayers.Single().Info.Name);
        protocol.Disconnected += session =>
        {
            Assert.ThrowsExactly<ObjectDisposedException>(() => _ = session.Self);
            events.Add($"{session.IsConnected}:{protocol.Session is null}");
        };
        protocol.Define<Value>(1, (ctx, value) => events.Add($"{ctx.Sender.Info.Name}:{ctx.IsLocal}:{value.Data}"));
        using var registration = network.Register(protocol);
        var state = Connect(Initial([5], 5), _ => { events.Add("queued"); return true; });
        var session = protocol.Session!;
        Assert.IsTrue(session.TryGetPlayer(1, out var self));
        Assert.AreSame(session.Self, self);
        Assert.AreSame(state.GetPlayer(2), session.CompatiblePlayers.Single());
        Assert.IsTrue(session.Send(Audience.Map, new Value(7)));
        Assert.IsTrue(session.Publish(Audience.Map, new Value(8)));
        network.Receive(2, new(5, [1, 9]));
        network.Disconnect();
        CollectionAssert.AreEqual(new[] { "peer", "queued", "queued", "self:True:8", "peer:False:9", "False:True" }, events);
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = session.Players);
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = session.CompatiblePlayers);
        Assert.ThrowsExactly<ObjectDisposedException>(() => session.TryGetPlayer(1, out _));
        Assert.ThrowsExactly<ObjectDisposedException>(() => session.IsCompatible(2));
        Assert.IsEmpty(errors);
    }

    [TestMethod]
    public void PlayerCallbacksSeeConsistentMembershipAcrossProtocols()
    {
        ModProtocol first = new("First", 1), second = new("Second", 1);
        using var registration = network.Register(first);
        using var other = network.Register(second);
        var state = Connect(Initial([5, 6]), _ => true);
        List<bool> observed = new();
        foreach (var protocol in new[] { first, second })
        {
            protocol.PlayerAvailable += player => observed.Add(first.Session!.IsCompatible(player.ID) && second.Session!.IsCompatible(player.ID));
            protocol.PlayerUnavailable += player => observed.Add(first.Session!.IsCompatible(player.ID) || second.Session!.IsCompatible(player.ID));
        }
        var peer = state.OnNewPlayerJoined(1, 3, new(3, "peer", "", "", Color.White), default);
        network.PlayerJoined(peer, [5, 6]);
        state.OnPlayerLeft(peer.ID);
        network.PlayerLeft(peer);
        CollectionAssert.AreEqual(new[] { true, true, false, false }, observed);
        Assert.IsEmpty(errors);
    }

    [TestMethod]
    public void SendErrorsAreReportedToCallerAndReceiveFailuresAreIsolated()
    {
        ModProtocol protocol = new("Demo", 1);
        int connected = 0, received = 0, queued = 0;
        protocol.Connected += _ => throw new InvalidOperationException();
        protocol.Connected += _ => connected++;
        Action<MessageContext, Value> handler = (_, _) => throw new InvalidOperationException();
        handler += (_, _) => received++;
        protocol.Define(1, handler);
        using var registration = network.Register(protocol);
        Connect(Initial([9], 9), _ => { queued++; return true; });
        Assert.AreEqual(1, connected);
        var session = protocol.Session!;
        Assert.ThrowsExactly<InvalidOperationException>(() => session.Send(default, new ChannelInfo("undefined")));
        Assert.ThrowsExactly<InvalidOperationException>(() => session.Send(default, new Value(0, () => throw new InvalidOperationException())));
        Assert.ThrowsExactly<PacketTooLargeException>(() => session.Publish(default, new Value(0, padding: PacketModSend.MaxPayloadSize)));
        network.Receive(2, new(9, [1]));
        network.Receive(2, new(9, [1, 2, 3]));
        network.Receive(2, new(9, [1, 2]));
        Assert.AreEqual(1, received);
        Assert.HasCount(4, errors);
        Assert.IsTrue(session.Send(default, new Value(1)));
        Assert.AreEqual(1, queued);
    }

    [TestMethod]
    public void UnregisterDuringNotificationStopsCallbacksAndDisconnectsOtherProtocols()
    {
        ModProtocol first = new("First", 1), second = new("Second", 1);
        using var registration = network.Register(first);
        using var other = network.Register(second);
        List<string> events = new();
        first.PlayerAvailable += _ => registration.Dispose();
        first.PlayerAvailable += _ => events.Add("stale");
        first.Disconnected += _ => events.Add("removed");
        second.PlayerAvailable += _ => events.Add("peer");
        second.Disconnected += _ => events.Add("disconnected");
        Connect(Initial([5, 6], 5, 6), _ => true);
        Assert.IsNull(first.Session);
        Assert.IsNull(second.Session);
        CollectionAssert.AreEqual(new[] { "disconnected" }, events);
        Assert.IsEmpty(errors);
    }

    [TestMethod]
    public void ReconnectDuringSerializationDoesNotSendAcrossConnections()
    {
        ModProtocol protocol = new("Demo", 1);
        protocol.Define<Value>(1, (_, _) => { });
        using var registration = network.Register(protocol);
        int queued = 0;
        void Reconnect() => Connect(Initial([3]), _ => { queued++; return true; });
        Reconnect();
        Assert.ThrowsExactly<ObjectDisposedException>(() => protocol.Session!.Send(default, new Value(1, () => { network.Disconnect(); Reconnect(); })));
        Assert.IsTrue(protocol.Session!.Send(default, new Value(2)));
        Assert.AreEqual(1, queued);
        Assert.IsEmpty(errors);
    }

    private readonly struct Value : IRefBinarySerializable<Value>
    {
        private readonly Action? onSerialize;
        private readonly int padding;
        public byte Data { get; }

        public Value(byte data, Action? onSerialize = null, int padding = 0)
        {
            Data = data;
            this.onSerialize = onSerialize;
            this.padding = padding;
        }

        public void Serialize(ref RefBinaryWriter writer)
        {
            onSerialize?.Invoke();
            writer.Write(Data);
            if (padding != 0)
                writer.WriteSpan(new byte[padding]);
        }

        public static Value Deserialize(ref RefBinaryReader reader) => new(reader.ReadByte());
    }
}
