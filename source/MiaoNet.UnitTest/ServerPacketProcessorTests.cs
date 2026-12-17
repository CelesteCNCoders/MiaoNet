using System.Threading.Channels;
using MiaoNet.Server;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging.Abstractions;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ServerPacketProcessorTests
{
    [TestMethod]
    public void RegisteredHandlerIsReachedThroughProcessor()
    {
        using ServerState state = new();
        ServerChannel channel = state.Channels[ChannelInfo.MainChannelID];
        ServerSession sender = CreateSession(state, channel, 1, out _);
        ServerSession recipient = CreateSession(state, channel, 2, out Channel<EnvelopedPacket> recipientQueue);
        ServerPacketProcessor processor = CreateProcessor(state);

        processor.HandlePacket(sender.Player, default, new PacketUpdateGlobalFlag(PlayerGlobalFlags.Paused));

        Assert.AreEqual(PlayerGlobalFlags.Paused, sender.Player.GlobalFlags);
        Assert.IsTrue(recipientQueue.Reader.TryRead(out EnvelopedPacket forwarded));
        Assert.IsInstanceOfType<PacketUpdateGlobalFlag>(forwarded.Packet);
    }

    [TestMethod]
    public async Task DuplicateResponseCompletesRequestOnlyOnce()
    {
        using ServerState state = new();
        ServerSession session = CreateSession(state, state.Channels[ChannelInfo.MainChannelID], 1, out Channel<EnvelopedPacket> queue);
        List<ServerRequestResultKind> results = [];
        bool accepted = session.TryRequest(new PacketPing(), result => results.Add(result.Kind), TimeSpan.FromSeconds(5));
        Assert.IsTrue(accepted);
        Assert.IsTrue(queue.Reader.TryRead(out EnvelopedPacket request));

        await session.HandlePacketAsync(PacketEnvelope.ReplyTo(request.Envelope.RequestID), new PacketPong());
        await session.HandlePacketAsync(
            PacketEnvelope.ReplyTo(request.Envelope.RequestID),
            new PacketPong()
        );

        CollectionAssert.AreEqual(new[] { ServerRequestResultKind.Success }, results);
    }

    [TestMethod]
    public async Task UnexpectedResponseTypeDisconnectsAndCompletesAsInvalid()
    {
        using ServerState state = new();
        ServerSession session = CreateSession(state, state.Channels[ChannelInfo.MainChannelID], 1, out Channel<EnvelopedPacket> queue);
        var pending = session.RequestAsync(new PacketPing(), TimeSpan.FromSeconds(2));
        Assert.IsTrue(queue.Reader.TryRead(out EnvelopedPacket request));

        await session.HandlePacketAsync(
            PacketEnvelope.ReplyTo(request.Envelope.RequestID),
            new PacketTeleportResponse(PacketTeleportResponse.TeleportFailedReason.NoSuchPlayer, null)
        );

        Assert.IsFalse(session.Player.Endpoint.TryQueuePacket(new PacketPing()));
        Assert.AreEqual(ServerRequestResultKind.Invalid, (await pending).Kind);
    }

    [TestMethod]
    public void UnknownNonResponsePacketDoesNotDisconnectConnection()
    {
        using ServerState state = new();
        ServerSession session = CreateSession(state, state.Channels[ChannelInfo.MainChannelID], 1, out _);

        CreateProcessor(state).HandlePacket(session.Player, default, new PacketPong());

        Assert.IsTrue(session.Player.Endpoint.TryQueuePacket(new PacketPing()));
    }

    [TestMethod]
    [DataRow("event")]
    [DataRow("grab")]
    [DataRow("release")]
    [DataRow("jump out")]
    [DataRow("channel chat")]
    [DataRow("map chat")]
    public async Task ScopedPacketDoesNotReachRecipientMovingOutOfScope(string kind)
    {
        using ServerState state = new();
        ServerChannel channel = state.Channels[ChannelInfo.MainChannelID];
        ServerChannel destination = state.CreateNewChannel(new ChannelInfo("other"));
        state.AddChannel(destination);
        PlayerLocation location = new("map", AreaMode.Normal, "room");
        ServerSession sender = CreateSession(state, channel, 1, out _, location);
        ServerSession recipient = CreateSession(state, channel, 2, out var queue, location);
        sender.Player.GlobalFlags = recipient.Player.GlobalFlags = PlayerGlobalFlags.Interactions;
        ServerPacketProcessor processor = CreateProcessor(state);
        IContextualPacket packet = kind switch
        {
            "event" => new PacketEmoteText("hello"),
            "grab" => new PacketPlayerGrabPlayer(recipient.Player.ID),
            "release" => new PacketPlayerGrabPlayer(recipient.Player.ID, Vector2.One),
            "jump out" => new PacketPlayerGrabJumpOut(recipient.Player.ID),
            "channel chat" => new PacketSendChatMessage(ServerChatChannel.ChannelID, "hello"),
            "map chat" => new PacketSendChatMessage(ServerChatChannel.MapID, "hello"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        Task handling;
        bool observed;
        state.StateLock.EnterWriteLock();
        try
        {
            handling = Task.Run(() => processor.HandlePacket(sender.Player, default, packet));
            observed = SpinWait.SpinUntil(() => state.StateLock.WaitingReadCount > 0 || handling.IsCompleted, TimeSpan.FromSeconds(5));
            state.PlayerChannelMove(recipient.Player, channel, destination);
        }
        finally
        {
            state.StateLock.ExitWriteLock();
        }

        await handling.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.IsTrue(observed, "Packet handling did not reach the state gate.");
        Assert.IsFalse(queue.Reader.TryRead(out _), "A packet reached the recipient in its previous scope.");
    }

    private static ServerPacketProcessor CreateProcessor(ServerState state)
    {
        ServerPacketBroadcaster broadcaster = new();
        return new(NullLogger<ServerPacketProcessor>.Instance, [
            new ServerPlayerGlobalFlagPacketHandler(broadcaster, state),
            new ServerChatPacketHandler(NullLogger<ServerChatPacketHandler>.Instance, state, ServerChatChannel.CreateDefaultChannels(), broadcaster, ServerTestOptions.KickReasons),
            new ServerPlayerEventPacketHandler(state, broadcaster, ServerTestOptions.KickReasons),
            new ServerPlayerInteractionPacketHandler(NullLogger<ServerPlayerInteractionPacketHandler>.Instance, state)
        ]);
    }

    private static ServerSession CreateSession(
        ServerState state,
        ServerChannel channel,
        int id,
        out Channel<EnvelopedPacket> queue,
        PlayerLocation? location = null
    )
    {
        ServerSession session = ServerTestSession.Create(channel, id, out queue);
        if (location is not null)
            session.Player.Location = location.Value;
        state.AddPlayer(session.Player);
        return session;
    }
}
