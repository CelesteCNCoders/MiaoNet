using System.Threading.Channels;
using MiaoNet.Server;
using MiaoNet.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class NetModServerTests
{
    [TestMethod]
    public void RegistrationPreservesOrderAndAnnouncesCompatibleIDsAcrossPrivateChannels()
    {
        using var services = new ServiceCollection().AddMiaoServer()
            .AddLogging()
            .Configure<AnnouncementsOptions>(options => options.English = new())
            .BuildServiceProvider();
        var state = services.GetRequiredService<ServerState>();
        var registration = services.GetRequiredService<ServerPlayerRegistration>();
        ServerChannel hidden = state.CreateNewChannel(new("!hidden"));
        state.AddChannel(hidden);
        var first = ServerTestSession.CreatePlayer(state.MainChannel, 1, out var firstQueue);
        var second = ServerTestSession.CreatePlayer(hidden, 2, out var secondQueue);
        ModProtocolInfo a = new("A", 1), b = new("B", 1), newer = new("A", 2);
        registration.Register(first, LanguageCode.English, new(() => registration.RemoveAndNotify(first), () => { }), a, b);
        registration.Register(second, LanguageCode.English, new(() => registration.RemoveAndNotify(second), () => { }), b, newer);

        Assert.IsTrue(firstQueue.Reader.TryRead(out var snapshot));
        var firstIDs = ((PacketClientInitial)snapshot.Packet).ProtocolIDs;
        Assert.IsTrue(secondQueue.Reader.TryRead(out snapshot));
        var initial = RefBinarySerialization.Deserialize<PacketClientInitial>(
            RefBinarySerialization.Serialize((PacketClientInitial)snapshot.Packet));
        CollectionAssert.AreEqual(new[] { firstIDs[1] }, initial.Players.Single().ProtocolIDs);
        Assert.AreEqual(firstIDs[1], initial.ProtocolIDs[0]);
        Assert.AreNotEqual(firstIDs[0], initial.ProtocolIDs[1]);
        Assert.IsTrue(firstQueue.Reader.TryRead(out var notification));
        var joined = RefBinarySerialization.Deserialize<PacketPlayerJoined>(
            RefBinarySerialization.Serialize((PacketPlayerJoined)notification.Packet));
        Assert.AreEqual(ChannelInfo.PrivateChannelVirtualID, joined.ChannelID);
        CollectionAssert.AreEqual(new[] { firstIDs[1] }, joined.ProtocolIDs);

        var third = ServerTestSession.CreatePlayer(state.MainChannel, 3, out var thirdQueue);
        registration.Register(third, LanguageCode.English, new(() => registration.RemoveAndNotify(third), () => { }), a);
        Assert.IsTrue(thirdQueue.Reader.TryRead(out snapshot));
        var peers = ((PacketClientInitial)snapshot.Packet).Players;
        CollectionAssert.AreEqual(new[] { firstIDs[0] }, peers.Single(p => p.PlayerID == first.ID).ProtocolIDs);
        Assert.IsEmpty(peers.Single(p => p.PlayerID == second.ID).ProtocolIDs);
        Assert.IsTrue(firstQueue.Reader.TryRead(out var firstNotice));
        Assert.IsTrue(secondQueue.Reader.TryRead(out var secondNotice));
        CollectionAssert.AreEqual(new[] { firstIDs[0] }, ((PacketPlayerJoined)firstNotice.Packet).ProtocolIDs);
        Assert.IsEmpty(((PacketPlayerJoined)secondNotice.Packet).ProtocolIDs);
    }

    [TestMethod]
    public void CapacityRejectsWholeDeclarationButExistingProtocolsRemainAvailable()
    {
        using ServerState state = new();
        using var scopeLock = state.StateLock.AcquireWriteLock();
        var known = new ModProtocolInfo("known", 1);
        int firstID = state.RegisterModProtocols([known]).Single();
        for (int i = 1; i < 16383; i++)
            state.RegisterModProtocols([new($"mod{i}", 1)]);

        Assert.ThrowsExactly<InvalidDataException>(() => state.RegisterModProtocols([new("X", 1), new("Y", 1)]));
        int lastID = state.RegisterModProtocols([new("Z", 1)]).Single();
        Assert.IsTrue(lastID > firstID && firstID > 0);
        Assert.ThrowsExactly<InvalidDataException>(() => state.RegisterModProtocols([new("X", 1)]));
        Assert.AreEqual(firstID, state.RegisterModProtocols([known]).Single());
    }

    [TestMethod]
    public void DeliveryUsesActualSenderAndFiltersByScopeAndProtocol()
    {
        using ServerState state = new();
        using (state.StateLock.AcquireWriteLock())
            state.RegisterModProtocols([new("Demo", 1), new("Demo", 2)]);
        ServerChannel other = state.CreateNewChannel(new("other"));
        state.AddChannel(other);
        var queues = new Dictionary<int, Channel<EnvelopedPacket>>();
        ServerPlayer Add(int id, ServerChannel channel, string map, int protocol = 1)
        {
            var player = ServerTestSession.CreatePlayer(channel, id, out var queue);
            player.ProtocolIDs = [protocol];
            player.Location = new(map, AreaMode.Normal, "room");
            state.AddPlayer(player);
            queues.Add(id, queue);
            return player;
        }

        var sender = Add(1, state.MainChannel, "a");
        Add(2, state.MainChannel, "a");
        Add(3, state.MainChannel, "b");
        Add(4, other, "a");
        Add(5, state.MainChannel, "a", 2);
        var dispatcher = CreateDispatcher(state);
        byte[] payload = [42, 0, 123];
        void Check(Audience audience, params int[] expected)
        {
            dispatcher.DispatchPacket(sender, PacketEnvelope.FromSender(99), new PacketModSend(1, audience, payload));
            foreach (var (id, queue) in queues)
            {
                if (expected.Contains(id))
                {
                    Assert.IsTrue(queue.Reader.TryRead(out var forwarded));
                    Assert.AreEqual(sender.ID, forwarded.Envelope.SenderPlayerID);
                    var delivery = (PacketModDelivery)forwarded.Packet;
                    Assert.AreEqual(1, delivery.ProtocolID);
                    CollectionAssert.AreEqual(payload, delivery.Payload);
                }
                Assert.IsFalse(queue.Reader.TryRead(out _));
            }
        }

        Check(Audience.Global, 2, 3, 4);
        Check(Audience.Channel, 2, 3);
        Check(Audience.Map, 2);
        Check(Audience.Player(4), 4);
        Check(Audience.Players([1, 2, 4, 5, 99]), 2, 4);
    }

    [TestMethod]
    public void UndeclaredProtocolDisconnectsWithoutDelivery()
    {
        using ServerState state = new();
        var sender = ServerTestSession.CreatePlayer(state.MainChannel, 1, out var queue);
        var recipient = ServerTestSession.CreatePlayer(state.MainChannel, 2, out var recipientQueue);
        recipient.ProtocolIDs = [1];
        state.AddPlayer(sender);
        state.AddPlayer(recipient);
        CreateDispatcher(state).DispatchPacket(sender, default, new PacketModSend(1, Audience.Global, [1, 0]));
        Assert.IsFalse(recipientQueue.Reader.TryRead(out _));
        Assert.IsTrue(queue.Reader.TryRead(out var disconnected));
        Assert.AreEqual(DisconnectReason.InvalidPacketWithState, ((PacketDisconnected)disconnected.Packet).Reason);
    }

    [TestMethod]
    public void ExcessivePayloadTrafficIsLimitedAcrossProtocols()
    {
        using ServerState state = new();
        using (state.StateLock.AcquireWriteLock())
            state.RegisterModProtocols([new("Demo", 1), new("Demo", 2)]);
        var sender = ServerTestSession.CreatePlayer(state.MainChannel, 1, out var queue);
        sender.ProtocolIDs = [1, 2];
        state.AddPlayer(sender);
        var dispatcher = CreateDispatcher(state);
        byte[] data = new byte[4096];
        for (int i = 0; i < 100; i++)
            dispatcher.DispatchPacket(sender, default, new PacketModSend(1 + i % 2, Audience.Global, data));
        Assert.IsTrue(queue.Reader.TryRead(out var disconnected));
        Assert.AreEqual(DisconnectReason.Kicked, ((PacketDisconnected)disconnected.Packet).Reason);
    }

    private static ServerPacketDispatcher CreateDispatcher(ServerState state)
    {
        ServerPacketHandlerRegister register = new();
        new ServerModPacketHandler(state, new(), NullLogger<ServerModPacketHandler>.Instance).Register(register);
        return new(register);
    }
}
