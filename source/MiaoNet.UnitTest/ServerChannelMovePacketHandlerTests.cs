using System.Threading.Channels;
using MiaoNet.Server;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging.Abstractions;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ServerChannelMovePacketHandlerTests
{
    [TestMethod]
    public void InvalidChannelNameDoesNotChangeMembership()
    {
        using ServerState state = new();
        ServerChannel main = state.Channels[ChannelInfo.MainChannelID];
        ServerPlayer sender = CreatePlayer(state, main, 1, "sender", PlayerLocation.Empty, out Channel<EnvelopedPacket> senderQueue);
        ServerPacketDispatcher dispatcher = CreateDispatcher(state);

        dispatcher.DispatchPacket(sender, default, new PacketPlayerChannelMove("invalid channel"));

        Assert.AreSame(main, sender.Channel);
        Assert.HasCount(1, state.Channels);
        Assert.IsTrue(senderQueue.Reader.TryRead(out EnvelopedPacket response));
        Assert.IsInstanceOfType<PacketPlayerChannelMoveFailed>(response.Packet);
    }

    [TestMethod]
    public void PublicChannelCreationIsQueuedBeforeMoveResponseAndMembershipChanges()
    {
        using ServerState state = new();
        ServerChannel main = state.Channels[ChannelInfo.MainChannelID];
        ServerPlayer sender = CreatePlayer(state, main, 1, "sender", PlayerLocation.Empty, out Channel<EnvelopedPacket> senderQueue);
        ServerPlayer observer = CreatePlayer(state, main, 2, "observer", PlayerLocation.Empty, out Channel<EnvelopedPacket> observerQueue);
        ServerPacketDispatcher dispatcher = CreateDispatcher(state);

        dispatcher.DispatchPacket(sender, default, new PacketPlayerChannelMove("new-room"));

        Assert.AreEqual("new-room", sender.Channel.Info.Name);
        Assert.Contains(sender, sender.Channel.Players);
        Assert.DoesNotContain(sender, main.Players);
        Assert.IsTrue(senderQueue.Reader.TryRead(out EnvelopedPacket senderCreated));
        Assert.IsInstanceOfType<PacketChannelCreated>(senderCreated.Packet);
        Assert.IsTrue(senderQueue.Reader.TryRead(out EnvelopedPacket senderResponse));
        Assert.IsInstanceOfType<PacketPlayerChannelMovedResponse>(senderResponse.Packet);
        Assert.IsTrue(observerQueue.Reader.TryRead(out EnvelopedPacket observerCreated));
        Assert.IsInstanceOfType<PacketChannelCreated>(observerCreated.Packet);
        Assert.IsTrue(observerQueue.Reader.TryRead(out EnvelopedPacket observerMoved));
        Assert.IsInstanceOfType<PacketPlayerChannelMovedNotification>(observerMoved.Packet);
    }

    [TestMethod]
    public void PrivateChannelMoveUsesVirtualIdOutsideChannelAndPresenceWithinChannel()
    {
        using ServerState state = new();
        ServerChannel main = state.Channels[ChannelInfo.MainChannelID];
        ServerChannel privateChannel = state.CreateNewChannel(new ChannelInfo("!private"));
        state.AddChannel(privateChannel);
        PlayerLocation senderLocation = new("map", AreaMode.Normal, "room");
        ServerPlayer sender = CreatePlayer(state, main, 1, "sender", senderLocation, out Channel<EnvelopedPacket> senderQueue);
        PlayerState senderState = new()
        {
            Position = new(10, 20),
            Animation = string.Empty,
            AnimationFrame = 0,
            Scale = Vector2.One,
            StateFlags = PlayerStateFlags.None,
            Dashes = 0,
            DeltaTime = 0,
            PlayerSpriteMode = default,
            HoldableInfo = default,
            FollowerInfos = [],
            WindDirection = default
        };
        sender.State = senderState;
        ServerPlayer sameMapPlayer = CreatePlayer(state, privateChannel, 2, "same-map", senderLocation, out Channel<EnvelopedPacket> sameMapQueue);
        ServerPlayer sameChannelPlayer = CreatePlayer(
            state,
            privateChannel,
            3,
            "same-channel",
            new PlayerLocation("other-map", AreaMode.Normal, "room"),
            out Channel<EnvelopedPacket> sameChannelQueue
        );
        ServerPlayer outsidePlayer = CreatePlayer(state, main, 4, "outside", PlayerLocation.Empty, out Channel<EnvelopedPacket> outsideQueue);
        ServerPacketDispatcher dispatcher = CreateDispatcher(state);

        dispatcher.DispatchPacket(sender, default, new PacketPlayerChannelMove("!private"));

        Assert.IsTrue(senderQueue.Reader.TryRead(out EnvelopedPacket created));
        Assert.IsInstanceOfType<PacketChannelCreated>(created.Packet);
        Assert.IsTrue(senderQueue.Reader.TryRead(out EnvelopedPacket responseEnvelope));
        Assert.IsInstanceOfType<PacketPlayerChannelMovedResponse>(responseEnvelope.Packet);
        PacketPlayerChannelMovedResponse response = (PacketPlayerChannelMovedResponse)responseEnvelope.Packet;
        Assert.AreEqual(privateChannel.ID, response.ChannelID);
        Assert.HasCount(2, response.ChannelPlayers!);

        Assert.IsTrue(sameMapQueue.Reader.TryRead(out EnvelopedPacket sameMapEnvelope));
        PacketPlayerChannelMovedNotification sameMapNotification = (PacketPlayerChannelMovedNotification)sameMapEnvelope.Packet;
        Assert.AreEqual(privateChannel.ID, sameMapNotification.ChannelID);
        Assert.IsNotNull(sameMapNotification.Presence);
        senderState.Position = new(90, 90);
        Assert.IsNotNull(sameMapNotification.InitialData);
        Assert.AreEqual(new Vector2(10, 20), sameMapNotification.InitialData.Value.InitialState.Position);

        Assert.IsTrue(sameChannelQueue.Reader.TryRead(out EnvelopedPacket sameChannelEnvelope));
        PacketPlayerChannelMovedNotification sameChannelNotification = (PacketPlayerChannelMovedNotification)sameChannelEnvelope.Packet;
        Assert.AreEqual(privateChannel.ID, sameChannelNotification.ChannelID);
        Assert.IsNotNull(sameChannelNotification.Presence);
        Assert.IsNull(sameChannelNotification.InitialData);

        Assert.IsTrue(outsideQueue.Reader.TryRead(out EnvelopedPacket outsideEnvelope));
        PacketPlayerChannelMovedNotification outsideNotification = (PacketPlayerChannelMovedNotification)outsideEnvelope.Packet;
        Assert.AreEqual(ChannelInfo.PrivateChannelVirtualID, outsideNotification.ChannelID);
        Assert.IsNull(outsideNotification.Presence);
    }

    private static ServerPacketDispatcher CreateDispatcher(ServerState state)
    {
        ServerPacketHandlerRegister register = new();
        new ServerChannelMovePacketHandler(NullLogger<ServerChannelMovePacketHandler>.Instance, state, new()).Register(register);
        return new(register);
    }

    private static ServerPlayer CreatePlayer(
        ServerState state,
        ServerChannel channel,
        int id,
        string name,
        PlayerLocation location,
        out Channel<EnvelopedPacket> queue
    )
    {
        ServerPlayer player = ServerTestSession.Create(
            channel, id, out queue, new PlayerInfo(id, name, string.Empty, string.Empty, Color.White)
        ).Player;
        player.Location = location;
        state.AddPlayer(player);
        return player;
    }
}
