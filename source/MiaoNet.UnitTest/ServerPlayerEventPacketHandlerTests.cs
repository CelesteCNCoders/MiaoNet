using System.Threading.Channels;
using MiaoNet.Server;
using MiaoNet.Shared;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ServerPlayerEventPacketHandlerTests
{
    [TestMethod]
    public void PlayerEventsForwardWithSenderEnvelopeOnlyToSyncEligiblePlayers()
    {
        using ServerState state = new();
        ServerChannel main = state.Channels[ChannelInfo.MainChannelID];
        ServerChannel otherChannel = state.CreateNewChannel(new ChannelInfo("other"));
        state.AddChannel(otherChannel);
        ServerPlayer sender = ServerTestSession.CreatePlayer(main, 1, out _);
        ServerPlayer sameChannel = ServerTestSession.CreatePlayer(main, 2, out Channel<EnvelopedPacket> sameQueue);
        ServerPlayer otherChannelPlayer = ServerTestSession.CreatePlayer(otherChannel, 3, out Channel<EnvelopedPacket> otherQueue);
        sender.Location = new("map", AreaMode.Normal, "room");
        sameChannel.Location = sender.Location;
        otherChannelPlayer.Location = sender.Location;
        state.AddPlayer(sender);
        state.AddPlayer(sameChannel);
        state.AddPlayer(otherChannelPlayer);

        ServerPacketHandlerRegister register = new();
        new ServerPlayerEventPacketHandler(state, new()).Register(register);
        ServerPacketDispatcher dispatcher = new(register);

        dispatcher.DispatchPacket(sender, default, new PacketEmote(new EmoteData(false, EmoteAtlasCategory.Gameplay, "", ["frame"])));
        Assert.IsTrue(sameQueue.Reader.TryRead(out EnvelopedPacket forwarded));
        Assert.IsInstanceOfType<PacketEmote>(forwarded.Packet);
        Assert.IsTrue(forwarded.Envelope.HasSender);
        Assert.AreEqual(sender.ID, forwarded.Envelope.SenderPlayerID);
        Assert.IsFalse(otherQueue.Reader.TryRead(out _));

        state.RemovePlayer(sender);
        state.RemovePlayer(sameChannel);
        state.RemovePlayer(otherChannelPlayer);
    }

    [TestMethod]
    public void DashTrailsForwardWithSenderEnvelopeOnlyToSyncEligiblePlayers()
    {
        using ServerState state = new();
        ServerChannel main = state.Channels[ChannelInfo.MainChannelID];
        ServerChannel otherChannel = state.CreateNewChannel(new ChannelInfo("other"));
        state.AddChannel(otherChannel);
        ServerPlayer sender = ServerTestSession.CreatePlayer(main, 1, out _);
        ServerPlayer sameChannel = ServerTestSession.CreatePlayer(main, 2, out Channel<EnvelopedPacket> sameQueue);
        ServerPlayer otherChannelPlayer = ServerTestSession.CreatePlayer(otherChannel, 3, out Channel<EnvelopedPacket> otherQueue);
        sender.Location = new("map", AreaMode.Normal, "room");
        sameChannel.Location = sender.Location;
        otherChannelPlayer.Location = sender.Location;
        state.AddPlayer(sender);
        state.AddPlayer(sameChannel);
        state.AddPlayer(otherChannelPlayer);

        ServerPacketHandlerRegister register = new();
        new ServerPlayerEventPacketHandler(state, new()).Register(register);
        ServerPacketDispatcher dispatcher = new(register);
        PacketPlayerDashTrail trail = new(new Vector2(10f, 20f), Vector2.One, Color.White);

        dispatcher.DispatchPacket(sender, default, trail);

        Assert.IsTrue(sameQueue.Reader.TryRead(out EnvelopedPacket forwarded));
        Assert.AreSame(trail, forwarded.Packet);
        Assert.IsTrue(forwarded.Envelope.HasSender);
        Assert.AreEqual(sender.ID, forwarded.Envelope.SenderPlayerID);
        Assert.IsFalse(otherQueue.Reader.TryRead(out _));

        state.RemovePlayer(sender);
        state.RemovePlayer(sameChannel);
        state.RemovePlayer(otherChannelPlayer);
    }

    [TestMethod]
    public void FireworksForwardWhenAllowedAndDisconnectWhenRateLimited()
    {
        using ServerState state = new();
        ServerChannel channel = state.Channels[ChannelInfo.MainChannelID];
        ServerPlayer sender = ServerTestSession.CreatePlayer(channel, 1, out _);
        ServerPlayer recipient = ServerTestSession.CreatePlayer(channel, 2, out Channel<EnvelopedPacket> recipientQueue);
        sender.Location = new("map", AreaMode.Normal, "room");
        recipient.Location = sender.Location;
        state.AddPlayer(sender);
        state.AddPlayer(recipient);
        ServerPacketHandlerRegister register = new();
        new ServerPlayerEventPacketHandler(state, new()).Register(register);
        ServerPacketDispatcher dispatcher = new(register);

        PacketCreateFireworks fireworks = new(Color.White, 1f);
        dispatcher.DispatchPacket(sender, default, fireworks);
        Assert.IsTrue(recipientQueue.Reader.TryRead(out EnvelopedPacket forwarded));
        Assert.IsInstanceOfType<PacketCreateFireworks>(forwarded.Packet);

        for (int i = 0; i < 1500; i++)
            dispatcher.DispatchPacket(sender, default, fireworks);

        Assert.IsFalse(sender.Endpoint.TryQueuePacket(new PacketPing()));
        state.RemovePlayer(sender);
        state.RemovePlayer(recipient);
    }
}
