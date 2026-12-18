using System.Threading.Channels;
using MiaoNet.Server;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging.Abstractions;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ServerChatPacketHandlerTests
{
    [TestMethod]
    public void ChannelChatQueuesOnlyWithinSelectedScope()
    {
        using ServerState state = new();
        ServerPacketBroadcaster broadcaster = new();
        ServerChatPacketHandler handler = new(
            NullLogger<ServerChatPacketHandler>.Instance,
            state,
            ServerChatChannel.CreateDefaultChannels(),
            broadcaster,
            ServerTestOptions.KickReasons
        );
        ServerChannel main = state.Channels[ChannelInfo.MainChannelID];
        ServerChannel otherChannel = state.CreateNewChannel(new ChannelInfo("other"));
        state.AddChannel(otherChannel);
        ServerPlayer sender = ServerTestSession.CreatePlayer(main, 1);
        ServerPlayer sameChannel = ServerTestSession.CreatePlayer(main, 2, out Channel<EnvelopedPacket> samePackets);
        ServerPlayer other = ServerTestSession.CreatePlayer(otherChannel, 3, out Channel<EnvelopedPacket> otherPackets);
        state.AddPlayer(sender);
        state.AddPlayer(sameChannel);
        state.AddPlayer(other);
        Dispatch(handler, sender, default, new PacketSendChatMessage(ServerChatChannel.ChannelID, "hello"));
        Assert.IsInstanceOfType<PacketChatMessage>(samePackets.Reader.TryRead(out var same) ? same.Packet : null);
        Assert.IsFalse(otherPackets.Reader.TryRead(out _));
        Assert.IsFalse(samePackets.Reader.TryRead(out _));
    }

    [TestMethod]
    public void PrivateMessageQueuesToCrossChannelTargetBeforeSuccessResponse()
    {
        using ServerState state = new();
        ServerPacketBroadcaster broadcaster = new();
        ServerChatPacketHandler handler = new(
            NullLogger<ServerChatPacketHandler>.Instance,
            state,
            ServerChatChannel.CreateDefaultChannels(),
            broadcaster,
            ServerTestOptions.KickReasons
        );
        ServerChannel main = state.Channels[ChannelInfo.MainChannelID];
        ServerChannel otherChannel = state.CreateNewChannel(new ChannelInfo("other"));
        state.AddChannel(otherChannel);
        ServerPlayer sender = ServerTestSession.CreatePlayer(main, 1, out Channel<EnvelopedPacket> senderPackets);
        ServerPlayer target = ServerTestSession.CreatePlayer(otherChannel, 2, out Channel<EnvelopedPacket> targetPackets);
        state.AddPlayer(sender);
        state.AddPlayer(target);
        PacketEnvelope request = PacketEnvelope.FromRequest(7);

        Dispatch(handler, sender, request, new PacketSendPrivateChatMessage(target.ID, "hello"));
        Assert.IsInstanceOfType<PacketChatMessage>(targetPackets.Reader.TryRead(out var message) ? message.Packet : null);
        Assert.IsTrue(senderPackets.Reader.TryRead(out var response));
        Assert.IsInstanceOfType<PacketSendPrivateChatMessageResponse>(response.Packet);
        Assert.IsTrue(response.Envelope.IsResponse);
    }

    [TestMethod]
    public void OversizedChannelMessageRequestsDisconnectWithoutBroadcast()
    {
        using ServerState state = new();
        ServerPacketBroadcaster broadcaster = new();
        ServerChatPacketHandler handler = new(
            NullLogger<ServerChatPacketHandler>.Instance,
            state,
            ServerChatChannel.CreateDefaultChannels(),
            broadcaster,
            ServerTestOptions.KickReasons
        );
        ServerPlayer sender = ServerTestSession.CreatePlayer(state.Channels[ChannelInfo.MainChannelID], 1);
        state.AddPlayer(sender);
        Dispatch(
            handler,
            sender,
            default,
            new PacketSendChatMessage(ServerChatChannel.PublicID, new string('x', PlayerLimits.MaxChatMessageLength + 1))
        );
        Assert.IsFalse(sender.Endpoint.TryQueuePacket(new PacketPing()));
    }

    [TestMethod]
    public void OversizedPrivateMessageRequestsDisconnect()
    {
        using ServerState state = new();
        ServerPacketBroadcaster broadcaster = new();
        ServerChatPacketHandler handler = new(
            NullLogger<ServerChatPacketHandler>.Instance,
            state,
            ServerChatChannel.CreateDefaultChannels(),
            broadcaster,
            ServerTestOptions.KickReasons
        );
        ServerPlayer sender = ServerTestSession.CreatePlayer(state.Channels[ChannelInfo.MainChannelID], 1);
        state.AddPlayer(sender);
        Dispatch(
            handler,
            sender,
            PacketEnvelope.FromRequest(7),
            new PacketSendPrivateChatMessage(2, new string('x', PlayerLimits.MaxChatMessageLength + 1))
        );
        Assert.IsFalse(sender.Endpoint.TryQueuePacket(new PacketPing()));
    }

    private static void Dispatch(
        ServerChatPacketHandler handler,
        ServerPlayer player,
        PacketEnvelope envelope,
        IContextualPacket packet
    )
    {
        ServerPacketHandlerRegister register = new();
        handler.Register(register);
        Assert.IsTrue(new ServerPacketDispatcher(register).DispatchPacket(player, envelope, packet));
    }
}
