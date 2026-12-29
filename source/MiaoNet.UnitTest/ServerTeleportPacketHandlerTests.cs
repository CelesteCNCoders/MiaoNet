using System.Threading.Channels;
using MiaoNet.Server;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging.Abstractions;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ServerTeleportPacketHandlerTests
{
    [TestMethod]
    public async Task AcceptedTargetResponseReturnsSessionToOriginalRequest()
    {
        ServerState state = new();
        ServerChannel channel = state.Channels[ChannelInfo.MainChannelID];
        ServerPlayer sender = ServerTestSession.CreatePlayer(channel, 1, out Channel<EnvelopedPacket> senderQueue);
        ServerSession targetSession = ServerTestSession.Create(channel, 2, out Channel<EnvelopedPacket> targetQueue);
        ServerPlayer target = targetSession.Player;
        state.AddPlayer(sender);
        state.AddPlayer(target);
        ServerPacketDispatcher dispatcher = CreateDispatcher(state);
        PacketEnvelope originalRequest = PacketEnvelope.FromRequest(29);

        dispatcher.DispatchPacket(sender, originalRequest, new PacketTeleportRequest(target.ID));
        Assert.IsTrue(targetQueue.Reader.TryRead(out EnvelopedPacket forwarded));
        Assert.IsInstanceOfType<PacketBeTeleportedRequest>(forwarded.Packet);
        Assert.IsTrue(forwarded.Envelope.HasRequestID);
        Assert.AreEqual(sender.ID, Assert.IsInstanceOfType<PacketBeTeleportedRequest>(forwarded.Packet).SourcePlayerID);

        PlayerSessionData session = new(
            Vector2.Zero,
            null,
            new PlayerSessionData.PlayerInventory(1, false, true, false),
            Array.Empty<string>(),
            Array.Empty<string>(),
            Array.Empty<PlayerSessionData.StringIntPair>(),
            Array.Empty<PlayerSessionData.StringIntPair>(),
            Array.Empty<PlayerSessionData.StringIntPair>(),
            Array.Empty<PlayerSessionData.StringIntPair>(),
            null,
            null,
            0,
            PlayerSessionData.SessionFlags.None,
            0,
            0,
            0,
            0,
            CoreModes.None
        );
        await targetSession.HandlePacketAsync(PacketEnvelope.ReplyTo(forwarded.Envelope.RequestID), new PacketBeTeleportedResponse(session));

        Assert.IsTrue(senderQueue.Reader.TryRead(out EnvelopedPacket responsePacket));
        Assert.IsTrue(responsePacket.Envelope.IsResponse);
        Assert.AreEqual(29, responsePacket.Envelope.RequestID);
        Assert.AreEqual(session, Assert.IsInstanceOfType<PacketTeleportResponse>(responsePacket.Packet).Session);
        state.RemovePlayer(sender);
        state.RemovePlayer(target);
    }

    [TestMethod]
    public void MissingOrOtherChannelTargetReturnsNoSuchPlayer()
    {
        ServerState state = new();
        ServerChannel main = state.Channels[ChannelInfo.MainChannelID];
        ServerChannel other = state.CreateNewChannel(new ChannelInfo("other"));
        state.AddChannel(other);
        ServerPlayer sender = ServerTestSession.CreatePlayer(main, 1, out Channel<EnvelopedPacket> senderQueue);
        ServerPlayer target = ServerTestSession.CreatePlayer(other, 2, out _);
        state.AddPlayer(sender);
        state.AddPlayer(target);
        ServerPacketDispatcher dispatcher = CreateDispatcher(state);

        dispatcher.DispatchPacket(sender, PacketEnvelope.FromRequest(1), new PacketTeleportRequest(target.ID));
        dispatcher.DispatchPacket(sender, PacketEnvelope.FromRequest(2), new PacketTeleportRequest(int.MaxValue));

        Assert.IsTrue(senderQueue.Reader.TryRead(out EnvelopedPacket first));
        Assert.AreEqual(PacketTeleportResponse.TeleportFailedReason.NoSuchPlayer,
            Assert.IsInstanceOfType<PacketTeleportResponse>(first.Packet).FailedReason);
        Assert.IsTrue(senderQueue.Reader.TryRead(out EnvelopedPacket second));
        Assert.AreEqual(PacketTeleportResponse.TeleportFailedReason.NoSuchPlayer,
            Assert.IsInstanceOfType<PacketTeleportResponse>(second.Packet).FailedReason);
        state.RemovePlayer(sender);
        state.RemovePlayer(target);
    }

    [TestMethod]
    public async Task RejectedTargetReturnsOtherDenied()
    {
        ServerState state = new();
        ServerChannel channel = state.Channels[ChannelInfo.MainChannelID];
        ServerPlayer sender = ServerTestSession.CreatePlayer(channel, 1, out Channel<EnvelopedPacket> senderQueue);
        ServerSession targetSession = ServerTestSession.Create(channel, 2, out Channel<EnvelopedPacket> targetQueue);
        ServerPlayer target = targetSession.Player;
        state.AddPlayer(sender);
        state.AddPlayer(target);
        ServerPacketDispatcher dispatcher = CreateDispatcher(state);

        dispatcher.DispatchPacket(sender, PacketEnvelope.FromRequest(7), new PacketTeleportRequest(target.ID));
        Assert.IsTrue(targetQueue.Reader.TryRead(out EnvelopedPacket forwarded));
        await targetSession.HandlePacketAsync(PacketEnvelope.ReplyTo(forwarded.Envelope.RequestID), new PacketBeTeleportedResponse(null));

        Assert.IsTrue(senderQueue.Reader.TryRead(out EnvelopedPacket response));
        Assert.AreEqual(PacketTeleportResponse.TeleportFailedReason.OtherDenied,
            Assert.IsInstanceOfType<PacketTeleportResponse>(response.Packet).FailedReason);
        state.RemovePlayer(sender);
        state.RemovePlayer(target);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ClosedOrRequestLimitedTargetReturnsOneFailure(bool closed)
    {
        using ServerState state = new();
        using CancellationTokenSource pending = new();
        ServerPlayer sender = ServerTestSession.CreatePlayer(state.MainChannel, 1, out Channel<EnvelopedPacket> senderQueue);
        ServerPlayer target = ServerTestSession.CreatePlayer(state.MainChannel, 2, out _);
        state.AddPlayer(sender);
        state.AddPlayer(target);
        if (closed)
            target.Endpoint.Disconnect(DisconnectReason.Kicked);
        else
        {
            for (int i = 0; i < ServerRequestManager.MaxPendingRequests; i++)
                Assert.IsTrue(target.Endpoint.TryRequest(new PacketBeTeleportedRequest(sender.ID), _ => { }, TimeSpan.FromMinutes(1), pending.Token));
        }

        CreateDispatcher(state).DispatchPacket(sender, PacketEnvelope.FromRequest(11), new PacketTeleportRequest(target.ID));
        pending.Cancel();

        Assert.IsTrue(senderQueue.Reader.TryRead(out EnvelopedPacket response));
        Assert.IsTrue(response.Envelope.IsResponse);
        Assert.AreEqual(11, response.Envelope.RequestID);
        Assert.AreEqual(PacketTeleportResponse.TeleportFailedReason.OtherDoesNotResponse,
            Assert.IsInstanceOfType<PacketTeleportResponse>(response.Packet).FailedReason);
        Assert.IsFalse(senderQueue.Reader.TryRead(out _));
    }

    private static ServerPacketDispatcher CreateDispatcher(ServerState state)
    {
        ServerPacketHandlerRegister register = new();
        new ServerTeleportPacketHandler(NullLogger<ServerTeleportPacketHandler>.Instance, state, TimeSpan.FromSeconds(1)).Register(register);
        return new(register);
    }
}

internal static class ServerTestSession
{
    public static ServerPlayer CreatePlayer(ServerChannel channel, int id, out Channel<EnvelopedPacket> queue)
        => Create(channel, id, out queue).Player;

    public static ServerSession Create(ServerChannel channel, int id, out Channel<EnvelopedPacket> queue)
        => Create(channel, id, new PlayerInfo(id, $"player{id}", string.Empty, string.Empty, Color.White), out queue);

    public static ServerSession Create(ServerChannel channel, int id, PlayerInfo info, out Channel<EnvelopedPacket> queue)
    {
        queue = Channel.CreateUnbounded<EnvelopedPacket>();
        return new(
            new TestNetworkConnection(),
            channel, id, info,
            NullLoggerFactory.Instance,
            new(TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(2), 4096),
            (_, _, _) => ValueTask.CompletedTask,
            new MiaoMetricsService(),
            queue
        );
    }

    private sealed class TestNetworkConnection : INetworkConnection
    {
        public string RemoteAddress => "test";
        public Stream Stream { get; } = new MemoryStream();
        public void Shutdown() { }
        public void Dispose() => Stream.Dispose();
    }
}
